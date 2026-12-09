using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Application.Matches;
using Atilen.Domain.Clubs;
using Atilen.Domain.Matches;
using Atilen.Domain.Reschedules;
using Atilen.Domain.Squads;
using Atilen.Domain.Teams;

namespace Atilen.Application.Reschedules;

public sealed record ListMyReschedulesQuery : IQuery<MyReschedulesDto>;

// Las de los equipos de quien mira: los del club, o los de las plantillas de las que es técnico vigente (solo los partidos de
// esa temporada). Solo con la licencia del club de cada equipo.
internal sealed class ListMyReschedulesHandler(
    ICurrentUser user, IClubStore clubs, ISquadStore squads, IMatchStore matches, IMatchRescheduleStore reschedules, ITeamStore teams,
    RescheduleAccess access, TimeProvider clock) : IQueryHandler<ListMyReschedulesQuery, MyReschedulesDto>
{
    private const int RecentDays = 14;
    private const int MaxItems = 30;

    public async Task<MyReschedulesDto> Handle(ListMyReschedulesQuery query, CancellationToken cancellationToken)
    {
        if (!user.IsAuthenticated) throw new UnauthenticatedException();
        var now = clock.GetUtcNow();

        // Equipo → temporada en la que es suyo (null: cualquiera, para el club).
        var mine = new Dictionary<Guid, HashSet<Guid>?>();
        if (user.ClubId is { } clubId && await clubs.GetByIdAsync(clubId, cancellationToken) is { } club)
            foreach (var team in club.Teams) mine[team.TeamId] = null;
        else if (user.CoachId is { } coachId)
            foreach (var squad in await squads.GetByCoachAsync(coachId, SquadAccess.Today(clock), cancellationToken))
            {
                if (!mine.TryGetValue(squad.TeamId, out var seasons) || seasons is null) mine[squad.TeamId] = seasons = [];
                seasons.Add(squad.SeasonId);
            }

        var licensed = new List<Guid>();
        foreach (var teamId in mine.Keys)
            if (await access.IsLicensedAsync(teamId, cancellationToken)) licensed.Add(teamId);
        if (licensed.Count == 0) return new MyReschedulesDto([], 0);

        var list = await reschedules.GetForTeamsAsync(licensed, now.AddDays(-RecentDays), cancellationToken);
        var matchMap = (await matches.GetByIdsAsync(list.Select(r => r.MatchId).Distinct(), cancellationToken)).ToDictionary(m => m.Id);
        var teamMap = (await teams.GetByIdsAsync(matchMap.Values.SelectMany(m => new[] { m.HomeTeamId, m.AwayTeamId }).Distinct(), cancellationToken))
            .ToDictionary(t => t.Id);

        var items = new List<RescheduleSummaryDto>();
        foreach (var r in list)
        {
            if (!matchMap.TryGetValue(r.MatchId, out var match)) continue;
            var myTeam = new[] { r.RequestedByTeamId, r.RespondingTeamId }
                .Where(licensed.Contains)
                .FirstOrDefault(t => mine[t] is not { } seasons || seasons.Contains(match.SeasonId));
            if (myTeam == Guid.Empty) continue;

            var status = r.StatusFor(match, now);
            var proposal = status == RescheduleStatus.Negotiating ? r.CurrentProposal : null;
            items.Add(new RescheduleSummaryDto(
                r.Id, MatchMapper.ToDto(match, teamMap), myTeam, RescheduleView.Name(r.OtherTeam(myTeam), teamMap), status,
                proposal is not null && r.AwaitingTeamId == myTeam, proposal?.KickoffAt, r.AgreedKickoffAt, r.FederationSentAt, r.UpdatedAt));
        }

        var shown = items.OrderByDescending(i => i.AwaitingMe).ThenByDescending(i => i.UpdatedAt).Take(MaxItems).ToList();
        return new MyReschedulesDto(shown, items.Count(i => i.AwaitingMe));
    }
}
