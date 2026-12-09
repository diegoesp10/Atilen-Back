using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Application.Squads.Injuries;
using Atilen.Application.Squads.Suspensions;
using Atilen.Domain.Alerts;
using Atilen.Domain.Clubs;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Grounds;
using Atilen.Domain.Matches;
using Atilen.Domain.Squads;
using Atilen.Domain.Teams;
using Atilen.Domain.Trainings;
using FluentValidation;

namespace Atilen.Application.Trainings;

// El cuerpo técnico vuelve a enviar la convocatoria a quien todavía no la ha abierto.
public sealed record ResendCallUpCommand(Guid SquadId, Guid MatchId) : ICommand<MatchCallUpDto>;

internal sealed class ResendCallUpHandler(
    ICurrentUser currentUser, ISquadStore squads, IClubStore clubs, IMatchStore matches, ITeamStore teams, ICallUpStore callUps,
    IGroundStore grounds, IAlertStore alerts, IUnitOfWork unitOfWork, IInjuryStore injuries, SuspensionReader suspensions, TimeProvider clock)
    : ICommandHandler<ResendCallUpCommand, MatchCallUpDto>
{
    public async Task<MatchCallUpDto> Handle(ResendCallUpCommand command, CancellationToken cancellationToken)
    {
        var squad = await Resolvers.SquadForStaffAsync(squads, currentUser, clubs, command.SquadId, clock, cancellationToken);
        var match = await CallUps.MatchOfSquadAsync(squad, command.MatchId, matches, cancellationToken);
        var now = clock.GetUtcNow();
        var callUp = await callUps.GetByMatchAsync(squad.Id, match.Id, cancellationToken);
        if (callUp is not { IsPublished: true })
            throw new DomainException(ErrorCode.CallUpNotPublished);
        if (match.KickoffAt <= now)
            throw new DomainException(ErrorCode.CallUpMatchStarted);

        // Solo a quien tiene cuenta: al que no la tiene no hay a quién enviársela.
        var linked = squad.ActivePlayers.Where(p => p.IsLinked).Select(p => p.Id).ToHashSet();
        var dto = await CallUps.MatchDtoAsync(match, teams, cancellationToken);
        var ground = callUp.MeetGroundId is { } groundId ? await grounds.GetByIdAsync(groundId, cancellationToken) : null;
        await CallUps.NotifyPlayersAsync(callUp, squad, dto, CallUps.PlaceOf(callUp, ground),
            callUp.UnseenEntries().Where(e => linked.Contains(e.SquadPlayerId)).ToList(), alerts, clock, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        var season = await matches.GetTeamMatchesAsync(squad.SeasonId, squad.TeamId, cancellationToken);
        return await CallUps.DetailAsync(callUp, squad, match, dto, true, TrainingAccess.ViewerEntry(squad, currentUser), now, grounds, teams,
            await InjuryView.LoadAsync(squad, currentUser, clock, clubs, injuries, cancellationToken), await suspensions.LoadAsync(squad, season, cancellationToken), cancellationToken,
            isNext: CallUps.NextToCallUp(season, now)?.Id == match.Id);
    }
}
