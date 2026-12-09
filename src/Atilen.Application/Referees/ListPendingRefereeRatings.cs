using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Application.Licensing;
using Atilen.Application.Matches;
using Atilen.Domain.Clubs;
using Atilen.Domain.Matches;
using Atilen.Domain.Referees;
using Atilen.Domain.Squads;
using Atilen.Domain.Teams;
using FluentValidation;

namespace Atilen.Application.Referees;

public sealed record ListPendingRefereeRatingsQuery : IQuery<IReadOnlyList<PendingRefereeRatingDto>>;

// Partidos recientes de los equipos de la cuenta con equipo arbitral, para que el panel recuerde puntuarlos.
internal sealed class ListPendingRefereeRatingsHandler(
    ICurrentUser currentUser,
    ILicenseGate licenses,
    IClubStore clubs,
    ISquadStore squads,
    IMatchStore matches,
    ITeamStore teams,
    IRefereeStore referees,
    TimeProvider clock) : IQueryHandler<ListPendingRefereeRatingsQuery, IReadOnlyList<PendingRefereeRatingDto>>
{
    private static readonly TimeSpan Window = TimeSpan.FromDays(30);

    public async Task<IReadOnlyList<PendingRefereeRatingDto>> Handle(ListPendingRefereeRatingsQuery query, CancellationToken cancellationToken)
    {
        await RefereeAccess.EnsureRaterAsync(currentUser, licenses, cancellationToken);
        var now = clock.GetUtcNow();
        var myTeams = new List<Guid>();
        if (currentUser.ClubId is { } clubId && await clubs.GetByIdAsync(clubId, cancellationToken) is { } club)
            myTeams.AddRange(club.Teams.Select(t => t.TeamId));
        else if (currentUser.CoachId is { } coachId)
            myTeams.AddRange((await squads.GetRefsByCoachAsync(coachId, SquadAccess.Today(clock), cancellationToken)).Select(s => s.TeamId));
        if (myTeams.Count == 0) return [];

        var ids = await referees.GetMatchesWithOfficialsAsync(myTeams, now - Window, cancellationToken);
        var list = (await matches.GetByIdsAsync(ids, cancellationToken)).Where(m => m.IsOver(now)).OrderByDescending(m => m.KickoffAt).ToList();
        var officials = (await referees.GetOfficialsByMatchesAsync(list.Select(m => m.Id), cancellationToken)).ToLookup(o => o.MatchId);
        var ratings = (await referees.GetRatingsByMatchesAsync(list.Select(m => m.Id), cancellationToken)).ToLookup(r => (r.MatchId, r.TeamId));
        var teamMap = (await teams.GetByIdsAsync(list.SelectMany(m => new[] { m.HomeTeamId, m.AwayTeamId }).Distinct(), cancellationToken)).ToDictionary(t => t.Id);

        var result = new List<PendingRefereeRatingDto>();
        foreach (var match in list)
        {
            var team = myTeams.Contains(match.HomeTeamId) ? match.HomeTeamId : match.AwayTeamId;
            var people = officials[match.Id].Count();
            var answers = ratings[(match.Id, team)].ToList();
            if (answers.Count >= people) continue;
            result.Add(new PendingRefereeRatingDto(
                MatchMapper.ToDto(match, teamMap), team, teamMap.GetValueOrDefault(team)?.Name ?? "Equipo", people, answers.Count, answers.Count(r => r.NoVote)));
        }
        return result;
    }
}
