using Atilen.Application.Common;
using Atilen.Domain.Competitions;
using Atilen.Domain.Referees;

namespace Atilen.Application.Referees;

// Cada vez que un árbitro ha estado en un partido, con la categoría del partido y las notas que le pusieron en él (cuántas
// puntuadas y su suma): la base de las cifras por categoría y función.
internal sealed record Appearance(Guid MatchId, Guid RefereeId, OfficialDuty Duty, RefereeCategory Category, DateTimeOffset? KickoffAt, int Scored, int ScoreSum);

internal sealed record RefereeName(string Name, string NormalizedName);

// Todas las designaciones con su categoría, los nombres de los árbitros y las ligas de cada categoría. Se arma con
// proyecciones mínimas (sin cargar partidos ni notas enteras) y se guarda en PublicDataCache: cambia con los datos
// reales y con cada nota, y las dos cosas invalidan lo guardado.
internal sealed record RefereeStats(
    IReadOnlyList<Appearance> Appearances, IReadOnlyDictionary<Guid, RefereeName> People, IReadOnlyDictionary<string, List<Guid>> CompetitionIds)
{
    public static Task<RefereeStats> GetAsync(
        IRefereeStore referees, ICompetitionStore competitions, ITerritoryStore territories, PublicDataCache cache, CancellationToken cancellationToken) =>
        cache.GetAsync("referee-stats", [PublicTags.Structure, PublicTags.Referees, PublicTags.AllMatches], ct => LoadAsync(referees, competitions, territories, ct), cancellationToken);

    private static async Task<RefereeStats> LoadAsync(
        IRefereeStore referees, ICompetitionStore competitions, ITerritoryStore territories, CancellationToken cancellationToken)
    {
        var all = await competitions.GetAllAsync(cancellationToken);
        var byId = (await territories.GetAllAsync(cancellationToken)).ToDictionary(t => t.Id);
        var categories = new Dictionary<Guid, RefereeCategory>();
        foreach (var competition in all)
        {
            var category = RefereeCategories.Of(competition, byId);
            foreach (var season in competition.Seasons) categories[season.Id] = category;
        }

        var notes = (await referees.GetAllScoresAsync(cancellationToken))
            .GroupBy(r => (r.MatchId, r.RefereeId))
            .ToDictionary(g => g.Key, g => (Count: g.Count(), Sum: g.Sum(r => r.Score)));
        var appearances = new List<Appearance>();
        foreach (var row in await referees.GetAllAppearancesAsync(cancellationToken))
        {
            if (row.SeasonId is not { } seasonId || !categories.TryGetValue(seasonId, out var category)) continue;
            var (count, sum) = notes.GetValueOrDefault((row.MatchId, row.RefereeId));
            appearances.Add(new Appearance(row.MatchId, row.RefereeId, row.Role.Duty(), category, row.KickoffAt, count, sum));
        }

        var people = (await referees.GetAllAsync(cancellationToken)).ToDictionary(r => r.Id, r => new RefereeName(r.Name, r.NormalizedName));
        var competitionIds = all.GroupBy(c => RefereeCategories.Key(c.Category)).ToDictionary(g => g.Key, g => g.Select(c => c.Id).ToList());
        return new RefereeStats(appearances, people, competitionIds);
    }
}
