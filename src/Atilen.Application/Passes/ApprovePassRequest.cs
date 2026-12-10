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

public sealed record ApprovePassRequestCommand(Guid RequestId, bool IncludesSheet, bool IncludesVideo, bool AllowsDownload, int? PriceCents) : ICommand<ClubPassRequestDto>;

internal sealed class ApprovePassRequestValidator : AbstractValidator<ApprovePassRequestCommand>
{
    public ApprovePassRequestValidator()
    {
        RuleFor(x => x.RequestId).NotEmpty();
        RuleFor(x => x.PriceCents).InclusiveBetween(0, MatchPass.MaxPriceCents).When(x => x.PriceCents.HasValue);
    }
}

internal sealed class ApprovePassRequestHandler(
    ICurrentUser currentUser,
    IClubStore clubs,
    IPlayerStore players,
    ICoachStore coaches,
    ISquadStore squads,
    IMatchPassRequestStore requests,
    IMatchStore matches,
    ITeamStore teams,
    IMatchVideoStore videos,
    IMatchPassStore passes,
    IMatchPassPriceStore prices,
    IAlertStore alerts,
    IPerformanceStore performances,
    IClubPayoutAccountStore accounts,
    IAuditLog audit,
    IOptions<PassOptions> options,
    IUnitOfWork unitOfWork,
    TimeProvider clock) : ICommandHandler<ApprovePassRequestCommand, ClubPassRequestDto>
{
    public async Task<ClubPassRequestDto> Handle(ApprovePassRequestCommand command, CancellationToken cancellationToken)
    {
        var (club, request) = await ClubPassRequests.OwnedAsync(command.RequestId, currentUser, clubs, requests, cancellationToken);
        var squad = await squads.GetByIdAsync(request.SquadId, cancellationToken)
            ?? throw new NotFoundException(ErrorCode.SquadNotFound, request.SquadId);

        if (command.IncludesVideo && !(await videos.GetByMatchAsync(request.MatchId, cancellationToken)).Any(v => v.SquadId == squad.Id))
            throw new ConflictException(ErrorCode.PassNoVideo);
        if (command.IncludesSheet && (await performances.GetBySquadAndMatchAsync(squad.Id, request.MatchId, cancellationToken)).Count == 0)
            throw new ConflictException(ErrorCode.PassNoSheet);

        var price = command.PriceCents
            ?? PassContext.Total(await PassContext.PricesAsync(club, squad.Id, request.MatchId, prices, cancellationToken), command.IncludesSheet, command.IncludesVideo);
        await PassSelling.EnsurePricesAllowedAsync(club.Id, [price], accounts, cancellationToken);

        var settings = options.Value;
        var now = clock.GetUtcNow();
        var pass = MatchPass.Create(
            squad.Id, squad.TeamId, request.MatchId, club.Id, command.IncludesSheet, command.IncludesVideo, command.AllowsDownload,
            price, settings.Currency, request.RequesterName, null, club.Id, now, TimeSpan.FromDays(settings.RedeemDays),
            request.RequesterUserId, request.Id, request.RequesterName);

        request.Approve(pass.Id, now);
        passes.Add(pass);
        await PassRequestAlerts.ResolveAsync(request, alerts, now, cancellationToken);
        await PassRequestAlerts.AnswerAsync(request, pass, club, matches, teams, players, coaches, clubs, alerts, now, cancellationToken);
        var match = await matches.GetByIdAsync(request.MatchId, cancellationToken);
        await audit.RecordAsync(
            AuditAction.PassRequestApproved, await PassAuditText.DescribeAsync(pass, match, teams, cancellationToken), club.Id,
            $"{PassAuditText.Detail(pass)}, solicitud {request.Id}", cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return (await ClubPassRequests.MapAsync(club, [request], matches, teams, videos, passes, prices, settings.Currency, cancellationToken))[0];
    }
}
