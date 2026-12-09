using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Application.Licensing;
using Atilen.Application.Matches;
using Atilen.Domain.Alerts;
using Atilen.Domain.Clubs;
using Atilen.Domain.Coaches;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Licensing;
using Atilen.Domain.Matches;
using Atilen.Domain.Passes;
using Atilen.Domain.Players;
using Atilen.Domain.Squads;
using Atilen.Domain.Teams;
using Atilen.Domain.Videos;
using FluentValidation;

namespace Atilen.Application.Passes;

public sealed record CreatePassRequestCommand(Guid SquadId, Guid MatchId, bool WantsSheet, bool WantsVideo, string? Message) : ICommand<MyPassRequestDto>;

internal sealed class CreatePassRequestValidator : AbstractValidator<CreatePassRequestCommand>
{
    public CreatePassRequestValidator()
    {
        RuleFor(x => x.SquadId).NotEmpty();
        RuleFor(x => x.MatchId).NotEmpty();
        RuleFor(x => x.Message).MaximumLength(300);
    }
}

internal sealed class CreatePassRequestHandler(
    ICurrentUser currentUser,
    ISquadStore squads,
    IClubStore clubs,
    ICoachStore coaches,
    IPlayerStore players,
    IMatchStore matches,
    ITeamStore teams,
    IMatchVideoStore videos,
    IMatchPassRequestStore requests,
    IAlertStore alerts,
    ILicenseGate licenses,
    IUnitOfWork unitOfWork,
    TimeProvider clock) : ICommandHandler<CreatePassRequestCommand, MyPassRequestDto>
{
    public async Task<MyPassRequestDto> Handle(CreatePassRequestCommand command, CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not { } userId) throw new UnauthenticatedException();

        var squad = await squads.GetByIdAsync(command.SquadId, cancellationToken)
            ?? throw new NotFoundException(ErrorCode.SquadNotFound, command.SquadId);

        if (await SquadAccess.IsInsiderAsync(squad, currentUser, clock, clubs, cancellationToken))
            throw new ConflictException(ErrorCode.PassOwnTeam);

        if (squad.Visibility != SquadVisibility.Public)
            throw new ForbiddenException(ErrorCode.PassRequestSquadPrivate);

        if (await licenses.StatusForTeamAsync(squad.TeamId, cancellationToken) == LicenseStatus.Expired)
            throw new ForbiddenException(ErrorCode.LicenseRequired);

        var club = await PassContext.OwnerClubAsync(squad, clubs, cancellationToken);
        var match = await PassContext.PlayedMatchOfSquadAsync(squad, command.MatchId, matches, clock, cancellationToken);

        if (command.WantsVideo && !(await videos.GetByMatchAsync(match.Id, cancellationToken)).Any(v => v.SquadId == squad.Id))
            throw new ConflictException(ErrorCode.PassNoVideo);

        if ((await requests.GetByRequesterAsync(userId, cancellationToken)).Any(r => r.IsPending && r.SquadId == squad.Id && r.MatchId == match.Id))
            throw new ConflictException(ErrorCode.PassRequestDuplicate);

        var now = clock.GetUtcNow();
        var name = await PassContext.AccountNameAsync(currentUser, clubs, coaches, players, cancellationToken);
        var request = MatchPassRequest.Create(
            squad.Id, squad.TeamId, match.Id, club.Id, userId, name, command.WantsSheet, command.WantsVideo, command.Message, now);
        requests.Add(request);

        var teamMap = await PassContext.TeamsOfAsync([match], teams, cancellationToken);
        var fixture = $"{teamMap.GetValueOrDefault(match.HomeTeamId)?.Name} - {teamMap.GetValueOrDefault(match.AwayTeamId)?.Name}";
        alerts.Add(Alert.Raise(
            club.Id, AlertKind.PassRequest, PassRequestAlerts.Key(request.Id), "Solicitud de acceso",
            $"{name} pide {PassRequestAlerts.Contents(request.WantsSheet, request.WantsVideo)} del {fixture}.",
            "/club/pases", null, now));

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return new MyPassRequestDto(
            request.Id, squad.Id, squad.TeamId, teamMap.GetValueOrDefault(squad.TeamId)?.Name ?? "Equipo", MatchMapper.ToDto(match, teamMap),
            request.WantsSheet, request.WantsVideo, request.Message, request.Status, request.CreatedAt, null, null, null, false, false, false);
    }
}
