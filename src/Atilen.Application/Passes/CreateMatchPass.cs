using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Audit;
using Atilen.Application.Common;
using Atilen.Domain.Alerts;
using Atilen.Domain.Audit;
using Atilen.Domain.Clubs;
using Atilen.Domain.Coaches;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Matches;
using Atilen.Domain.Passes;
using Atilen.Domain.Performances;
using Atilen.Domain.Players;
using Atilen.Domain.Squads;
using Atilen.Domain.Teams;
using Atilen.Domain.Videos;
using FluentValidation;
using Microsoft.Extensions.Options;

namespace Atilen.Application.Passes;

public sealed record CreateMatchPassCommand(
    Guid SquadId,
    Guid MatchId,
    bool IncludesSheet,
    bool IncludesVideo,
    bool AllowsDownload,
    int? PriceCents,
    string? Recipient,
    PassRecipientRef? SendTo = null) : ICommand<MatchPassDto>;

internal sealed class CreateMatchPassValidator : AbstractValidator<CreateMatchPassCommand>
{
    public CreateMatchPassValidator()
    {
        RuleFor(x => x.SquadId).NotEmpty();
        RuleFor(x => x.MatchId).NotEmpty();
        RuleFor(x => x.PriceCents).InclusiveBetween(0, MatchPass.MaxPriceCents).When(x => x.PriceCents.HasValue);
        RuleFor(x => x.Recipient).MaximumLength(100);
        When(x => x.SendTo is not null, () =>
        {
            RuleFor(x => x.SendTo!.Kind).IsInEnum();
            RuleFor(x => x.SendTo!.Id).NotEmpty();
        });
    }
}

// Generar un pase, desde el acta interna o desde «Mis pases». Mandado a una cuenta (sendTo), solo ella puede canjearlo:
// le llega a la campanita y le espera en «Por canjear». La cuenta tiene que salir en el buscador de destinatarios.
internal sealed class CreateMatchPassHandler(
    ICurrentUser currentUser,
    ISquadStore squads,
    IClubStore clubs,
    ICoachStore coaches,
    IPlayerStore players,
    ICoachAppointmentStore appointments,
    IMatchStore matches,
    ITeamStore teams,
    IMatchPassStore passes,
    IMatchPassRequestStore requests,
    IMatchPassPriceStore prices,
    IMatchVideoStore videos,
    IPerformanceStore performances,
    IClubPayoutAccountStore accounts,
    IAlertStore alerts,
    IAuditLog audit,
    IOptions<PassOptions> options,
    IUnitOfWork unitOfWork,
    TimeProvider clock) : ICommandHandler<CreateMatchPassCommand, MatchPassDto>
{
    public async Task<MatchPassDto> Handle(CreateMatchPassCommand command, CancellationToken cancellationToken)
    {
        var squad = await Resolvers.SquadForGrantingAccessAsync(squads, currentUser, clubs, command.SquadId, clock, cancellationToken);
        var club = await PassContext.OwnerClubAsync(squad, clubs, cancellationToken);
        var match = await PassContext.PlayedMatchOfSquadAsync(squad, command.MatchId, matches, clock, cancellationToken);

        if (command.IncludesVideo && !(await videos.GetByMatchAsync(match.Id, cancellationToken)).Any(v => v.SquadId == squad.Id))
            throw new ConflictException(ErrorCode.PassNoVideo);
        if (command.IncludesSheet && (await performances.GetBySquadAndMatchAsync(squad.Id, match.Id, cancellationToken)).Count == 0)
            throw new ConflictException(ErrorCode.PassNoSheet);

        var recipient = command.SendTo is { } to
            ? await PassRecipients.CheckAsync(
                squad, club, to, currentUser, new(clubs, coaches, players, appointments, squads, passes, requests, teams), clock, cancellationToken)
            : null;

        var price = command.PriceCents
            ?? PassContext.Total(await PassContext.PricesAsync(club, squad.Id, match.Id, prices, cancellationToken), command.IncludesSheet, command.IncludesVideo);
        await PassSelling.EnsurePricesAllowedAsync(club.Id, [price], accounts, cancellationToken);

        var settings = options.Value;
        var now = clock.GetUtcNow();
        var coachId = currentUser.ClubId is null ? currentUser.CoachId : null;
        var pass = MatchPass.Create(
            squad.Id, squad.TeamId, match.Id, club.Id, command.IncludesSheet, command.IncludesVideo, command.AllowsDownload,
            price, settings.Currency, command.Recipient, coachId, currentUser.ClubId, now, TimeSpan.FromDays(settings.RedeemDays),
            recipient?.UserId, null, recipient?.AccountName);

        passes.Add(pass);
        if (recipient is not null)
        {
            // Quien lo manda: el club o el técnico, con su equipo (el que da el pase).
            var giver = coachId is { } id && await coaches.GetByIdAsync(id, cancellationToken) is { } coach
                ? $"{coach.DisplayName} ({club.Name})"
                : club.Name;
            alerts.Add(PassSentAlerts.For(pass, recipient, giver, await PassSentAlerts.FixtureAsync(match, teams, cancellationToken), now));
        }

        await audit.RecordAsync(AuditAction.PassGiven, await PassAuditText.DescribeAsync(pass, match, teams, cancellationToken), club.Id, PassAuditText.Detail(pass), cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return PassContext.ToDto(pass, now);
    }
}
