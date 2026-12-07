using System.ComponentModel;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Application.Competitions;
using Atilen.Application.Jobs;
using Atilen.Application.Seasons;
using Atilen.Domain.Competitions;
using Atilen.Domain.Matches;

namespace Atilen.Application.Stats.PreviewAccuracy;

public sealed record PreviewAccuracyMatchdayStatusDto(
    int Matchday,
    PreviewTallyDto Tally,
    [property: Description("Cuándo cambió por última vez lo guardado de la jornada; null si aún no tiene nada contado.")]
    DateTimeOffset? UpdatedAt,
    [property: Description("Partidos jugados de la jornada que faltan por contar o han cambiado desde que se contaron.")]
    int Pending);

public sealed record PreviewAccuracyLeagueStatusDto(
    Guid CompetitionId,
    string Name,
    TerritoryDto Territory,
    PreviewTallyDto Tally,
    [property: Description("Última jornada con partidos contados; null si ninguna.")]
    int? LastMatchday,
    DateTimeOffset? UpdatedAt,
    int Pending,
    [property: Description("Cada jornada con partidos jugados, de la última a la primera.")]
    IReadOnlyList<PreviewAccuracyMatchdayStatusDto> Matchdays);

public sealed record PreviewAccuracyStatusDto(
    [property: Description("Temporada elegida (X-Season).")]
    string? SeasonLabel,
    PreviewTallyDto Total,
    DateTimeOffset? UpdatedAt,
    [property: Description("Partidos jugados de la temporada que faltan por contar o han cambiado desde que se contaron: con 0, los aciertos están al día.")]
    int Pending,
    [property: Description("Las ligas de la temporada con algún partido jugado, en el orden de la app.")]
    IReadOnlyList<PreviewAccuracyLeagueStatusDto> Leagues,
    [property: Description("El trabajo que lo calcula (preview-accuracy): estado, próxima y última ejecución.")]
    JobDto? Job);

public sealed record GetPreviewAccuracyStatusQuery : IQuery<PreviewAccuracyStatusDto>;

// Para la administración: lo que hay guardado de cada liga y jornada de la temporada elegida, cuándo cambió y qué falta
// por contar (partidos jugados sin su previa guardada o con otro resultado que el contado), sin caché.
internal sealed class GetPreviewAccuracyStatusHandler(
    ICompetitionStore competitions,
    ITerritoryStore territories,
    IMatchStore matches,
    IMatchPreviewCheckStore checks,
    ISeasonContext seasons,
    IJobsMonitor jobs) : IQueryHandler<GetPreviewAccuracyStatusQuery, PreviewAccuracyStatusDto>
{
    public async Task<PreviewAccuracyStatusDto> Handle(GetPreviewAccuracyStatusQuery query, CancellationToken cancellationToken)
    {
        var year = await seasons.SelectedAsync(cancellationToken);
        var territoryMap = (await territories.GetAllAsync(cancellationToken)).ToDictionary(t => t.Id);
        var picked = (await competitions.GetAllAsync(cancellationToken))
            .OrderBy(c => c.SortOrder).ThenBy(c => c.Name)
            .Select(c => (Competition: c, Season: Resolvers.SeasonFor(c, year)))
            .Where(x => x.Season is not null)
            .ToList();
        var seasonIds = picked.Select(x => x.Season!.Id).ToList();
        var played = (await matches.GetBySeasonsAsync(seasonIds, cancellationToken))
            .Where(m => m.Status == MatchStatus.Played && m.Score is not null)
            .ToLookup(m => m.SeasonId);
        var stored = (await checks.GetBySeasonsAsync(seasonIds, cancellationToken)).ToLookup(c => c.SeasonId);

        var leagues = new List<PreviewAccuracyLeagueStatusDto>();
        var labels = new HashSet<string>();
        foreach (var (competition, season) in picked)
        {
            var seasonChecks = stored[season!.Id].ToList();
            var pending = Pending(played[season.Id], seasonChecks);
            if (seasonChecks.Count == 0 && pending.Count == 0) continue;
            labels.Add(season.Label);

            var byMatchday = seasonChecks.ToLookup(c => c.Matchday);
            var matchdays = byMatchday.Select(g => g.Key).Union(pending.Keys)
                .OrderDescending()
                .Select(day => new PreviewAccuracyMatchdayStatusDto(
                    day, PreviewTallyDto.Of(byMatchday[day].ToList()), LastChange(byMatchday[day]), pending.GetValueOrDefault(day)))
                .ToList();
            leagues.Add(new PreviewAccuracyLeagueStatusDto(
                competition.Id, competition.Name, TerritoryDto.Of(competition.TerritoryId, territoryMap), PreviewTallyDto.Of(seasonChecks),
                seasonChecks.Count == 0 ? null : seasonChecks.Max(c => c.Matchday), LastChange(seasonChecks), pending.Values.Sum(), matchdays));
        }

        var all = stored.SelectMany(g => g).ToList();
        return new PreviewAccuracyStatusDto(
            year?.Label ?? (labels.Count == 1 ? labels.First() : null),
            PreviewTallyDto.Of(all),
            leagues.Max(l => l.UpdatedAt),
            leagues.Sum(l => l.Pending),
            leagues,
            await jobs.GetJobAsync(JobNames.PreviewAccuracy, cancellationToken));
    }

    // Por jornada, lo que el trabajo aún tiene que poner al día: jugados sin contar, contados con otro resultado (o en otra
    // jornada) y contados que ya no están jugados.
    private static Dictionary<int, int> Pending(IEnumerable<Match> played, IReadOnlyCollection<MatchPreviewCheck> seasonChecks)
    {
        var byMatch = seasonChecks.ToDictionary(c => c.MatchId);
        var pending = new Dictionary<int, int>();
        var seen = new HashSet<Guid>();
        foreach (var match in played)
        {
            seen.Add(match.Id);
            if (byMatch.TryGetValue(match.Id, out var check)
                && (check.HomeGoals, check.AwayGoals, check.Matchday) == (match.Score!.Home, match.Score.Away, match.Matchday))
                continue;
            pending[match.Matchday] = pending.GetValueOrDefault(match.Matchday) + 1;
        }
        foreach (var check in seasonChecks.Where(c => !seen.Contains(c.MatchId)))
            pending[check.Matchday] = pending.GetValueOrDefault(check.Matchday) + 1;
        return pending;
    }

    private static DateTimeOffset? LastChange(IEnumerable<MatchPreviewCheck> checks) =>
        checks.Select(c => (DateTimeOffset?)c.UpdatedAt).Max();
}
