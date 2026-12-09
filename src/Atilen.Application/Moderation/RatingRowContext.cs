using Atilen.Domain.Matches;
using Atilen.Domain.Referees;
using Atilen.Domain.Teams;

namespace Atilen.Application.Moderation;

// Lo que la moderación enseña de cada nota: el árbitro, el partido y los equipos, pedidos juntos para todas.
internal sealed record RatingRowContext(
    IReadOnlyDictionary<Guid, Referee> People, IReadOnlyDictionary<Guid, Match> Matches, IReadOnlyDictionary<Guid, Team> Teams)
{
    public static async Task<RatingRowContext> LoadAsync(
        IReadOnlyList<RefereeRating> ratings, IRefereeStore referees, IMatchStore matches, ITeamStore teams, CancellationToken cancellationToken)
    {
        var people = (await referees.GetByIdsAsync(ratings.Select(r => r.RefereeId), cancellationToken)).ToDictionary(r => r.Id);
        var matchMap = (await matches.GetByIdsAsync(ratings.Select(r => r.MatchId).Distinct(), cancellationToken)).ToDictionary(m => m.Id);
        var teamIds = matchMap.Values.SelectMany(m => new[] { m.HomeTeamId, m.AwayTeamId }).Concat(ratings.Select(r => r.TeamId)).Distinct();
        var teamMap = (await teams.GetByIdsAsync(teamIds, cancellationToken)).ToDictionary(t => t.Id);
        return new RatingRowContext(people, matchMap, teamMap);
    }

    public string Team(Guid id) => Teams.GetValueOrDefault(id)?.Name ?? "Equipo";

    public string RefereeName(RefereeRating rating) => People.GetValueOrDefault(rating.RefereeId)?.Name ?? "Árbitro";

    public (DateTimeOffset KickoffAt, string Home, string Away) Fixture(RefereeRating rating) =>
        Matches.GetValueOrDefault(rating.MatchId) is { } match
            ? (match.KickoffAt, Team(match.HomeTeamId), Team(match.AwayTeamId))
            : (rating.CreatedAt, "Local", "Visitante");
}
