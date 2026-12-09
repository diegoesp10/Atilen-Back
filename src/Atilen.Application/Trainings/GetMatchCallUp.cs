using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Squads.Injuries;
using Atilen.Application.Squads.Suspensions;
using Atilen.Domain.Clubs;
using Atilen.Domain.Grounds;
using Atilen.Domain.Matches;
using Atilen.Domain.Squads;
using Atilen.Domain.Teams;
using Atilen.Domain.Trainings;

namespace Atilen.Application.Trainings;

public sealed record GetMatchCallUpQuery(Guid SquadId, Guid MatchId) : IQuery<MatchCallUpDto>;

internal sealed class GetMatchCallUpHandler(
    ICurrentUser currentUser, ISquadStore squads, IClubStore clubs, IMatchStore matches, ITeamStore teams, ICallUpStore callUps, IGroundStore grounds, IInjuryStore injuries,
    SuspensionReader suspensions, TimeProvider clock)
    : IQueryHandler<GetMatchCallUpQuery, MatchCallUpDto>
{
    public async Task<MatchCallUpDto> Handle(GetMatchCallUpQuery query, CancellationToken cancellationToken)
    {
        var squad = await TrainingAccess.SquadForViewerAsync(squads, clubs, currentUser, query.SquadId, clock, cancellationToken);
        var match = await CallUps.MatchOfSquadAsync(squad, query.MatchId, matches, cancellationToken);
        var manager = await TrainingAccess.CanEditAsync(squad, currentUser, clock, clubs, cancellationToken);
        var seesAll = await TrainingAccess.SeesAllAsync(squad, currentUser, clock, clubs, cancellationToken);
        var callUp = await callUps.GetByMatchAsync(squad.Id, match.Id, cancellationToken);
        // El borrador es cosa del cuerpo técnico (el club lo ve, sin tocarlo): a los jugadores les llega cuando se publica.
        if (callUp is { IsPublished: false } && !seesAll && !currentUser.IsAdmin) callUp = null;

        var dto = await CallUps.MatchDtoAsync(match, teams, cancellationToken);
        // Sin número fijo, al preguntar a cuántos se convoca se propone el de la última convocatoria.
        var suggested = manager && squad.CallUpSize is null && callUp?.Size is null ? await callUps.GetLatestSizeAsync(squad.Id, cancellationToken) : null;
        var now = clock.GetUtcNow();
        var season = await matches.GetTeamMatchesAsync(squad.SeasonId, squad.TeamId, cancellationToken);
        return await CallUps.DetailAsync(callUp, squad, match, dto, manager, TrainingAccess.ViewerEntry(squad, currentUser), now, grounds, teams,
            await InjuryView.LoadAsync(squad, currentUser, clock, clubs, injuries, cancellationToken), await suspensions.LoadAsync(squad, season, cancellationToken), cancellationToken,
            suggested, CallUps.NextToCallUp(season, now)?.Id == match.Id, seesAll);
    }
}
