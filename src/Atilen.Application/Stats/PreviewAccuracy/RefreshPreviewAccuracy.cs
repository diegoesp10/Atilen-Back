using System.Globalization;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Application.Jobs;
using Atilen.Application.Matches.GetMatchPreview;
using Atilen.Application.Seasons;
using Atilen.Domain.Common;
using Atilen.Domain.Competitions;
using Atilen.Domain.Matches;

namespace Atilen.Application.Stats.PreviewAccuracy;

public sealed record RefreshPreviewAccuracyCommand : ICommand<PreviewAccuracyRefreshed>;

// Lo que ha cambiado en la temporada de una liga: las jornadas tocadas y cuántos partidos.
public sealed record PreviewLeagueChange(Guid CompetitionId, string League, string SeasonLabel, bool CurrentSeason, IReadOnlyList<int> Matchdays, int Matches);

public sealed record PreviewAccuracyRefreshed(
    int Matches,
    int Leagues,
    int Added,
    int Changed,
    int Removed,
    IReadOnlyList<PreviewLeagueChange> Changes,
    string? CurrentSeasonLabel,
    int CurrentMatches,
    int CurrentHits)
{
    private const int LeaguesInSummary = 6;
    private static readonly CultureInfo Spanish = CultureInfo.GetCultureInfo("es-ES");

    public bool AnyChange => Added + Changed + Removed > 0;

    // Para el historial de /jobs: «8 nuevos: 1ª AsturFútbol J14 (8 partidos); temporada 2026/2027: acierta el 52 % de 1.154».
    public string Describe()
    {
        var head = AnyChange
            ? $"{string.Join(", ", Counts())}: {Touched(Changes)}"
            : $"Sin cambios: {Count(Matches)} {(Matches == 1 ? "partido" : "partidos")} de {Count(Leagues)} {(Leagues == 1 ? "liga" : "ligas")} al día";
        if (CurrentSeasonLabel is null || CurrentMatches == 0) return head;
        var rate = (int)Math.Round(CurrentHits * 100.0 / CurrentMatches, MidpointRounding.AwayFromZero);
        return $"{head}; temporada {CurrentSeasonLabel}: acierta el {rate} % de {Count(CurrentMatches)}";
    }

    private IEnumerable<string> Counts()
    {
        if (Added > 0) yield return Added == 1 ? "1 nuevo" : $"{Count(Added)} nuevos";
        if (Changed > 0) yield return Changed == 1 ? "1 actualizado" : $"{Count(Changed)} actualizados";
        if (Removed > 0) yield return Removed == 1 ? "1 quitado (ya no está jugado)" : $"{Count(Removed)} quitados (ya no están jugados)";
    }

    private static string Touched(IReadOnlyList<PreviewLeagueChange> changes)
    {
        if (changes.Count == 0) return "partidos que ya no están en ninguna liga";
        var shown = changes.Take(LeaguesInSummary).Select(c =>
            $"{c.League}{(c.CurrentSeason ? "" : $" {c.SeasonLabel}")} {MatchdayRanges(c.Matchdays)} ({c.Matches} {(c.Matches == 1 ? "partido" : "partidos")})");
        var rest = changes.Count - LeaguesInSummary;
        return string.Join(", ", shown) + (rest > 0 ? $" y {rest} {(rest == 1 ? "liga más" : "ligas más")}" : "");
    }

    // «J14», «J13–J14», «J3, J7–J9».
    internal static string MatchdayRanges(IReadOnlyList<int> matchdays)
    {
        var parts = new List<string>();
        for (var i = 0; i < matchdays.Count; i++)
        {
            var start = matchdays[i];
            while (i + 1 < matchdays.Count && matchdays[i + 1] == matchdays[i] + 1) i++;
            parts.Add(start == matchdays[i] ? $"J{start}" : $"J{start}–J{matchdays[i]}");
        }
        return string.Join(", ", parts);
    }

    private static string Count(int value) => value.ToString("N0", Spanish);
}

// Rehace la previa de cada partido jugado de todas las ligas y temporadas, la misma de la pantalla del partido
// (PreviewChecks: solo con lo jugado antes de su inicio), y guarda solo lo que cambia: los partidos recién jugados, los de
// después de un resultado corregido (su previa ya sabe otra cosa) y los que dejan de estar jugados. Es barato (una pasada
// por temporada, en memoria) y lo lanza el trabajo «Aciertos de la previa» cada vez que llegan resultados.
internal sealed class RefreshPreviewAccuracyHandler(
    ICompetitionStore competitions,
    IMatchStore matches,
    IMatchPreviewCheckStore checks,
    ISeasonContext seasons,
    IJobProgress progress,
    IUnitOfWork unitOfWork,
    TimeProvider clock) : ICommandHandler<RefreshPreviewAccuracyCommand, PreviewAccuracyRefreshed>
{
    private const string Job = JobNames.PreviewAccuracy;

    public async Task<PreviewAccuracyRefreshed> Handle(RefreshPreviewAccuracyCommand command, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var leagues = (await competitions.GetAllAsync(cancellationToken)).OrderBy(c => c.SortOrder).ThenBy(c => c.Name).ToList();
        var leagueSeasons = leagues
            .SelectMany(c => c.Seasons.OrderBy(s => s.StartsOn).Select(s => new LeagueSeason(c, s)))
            .ToList();
        var bySeason = leagueSeasons.ToDictionary(x => x.Season.Id);
        var played = (await matches.GetBySeasonsAsync(bySeason.Keys, cancellationToken)).ToLookup(m => m.SeasonId);
        var stored = (await checks.GetAllAsync(cancellationToken)).ToDictionary(c => c.MatchId);

        var current = await seasons.CurrentAsync(cancellationToken);
        var currentSeasons = leagues.Select(c => Resolvers.SeasonFor(c, current)?.Id).OfType<Guid>().ToHashSet();

        var touched = new Dictionary<Guid, SortedDictionary<int, int>>();
        void Touch(Guid seasonId, int matchday)
        {
            if (!touched.TryGetValue(seasonId, out var days)) touched[seasonId] = days = [];
            days[matchday] = days.GetValueOrDefault(matchday) + 1;
        }

        var kept = new HashSet<Guid>();
        int added = 0, changed = 0, currentMatches = 0, currentHits = 0;
        var leaguesCounted = new HashSet<Guid>();
        for (var i = 0; i < leagueSeasons.Count; i++)
        {
            var (competition, season) = leagueSeasons[i];
            progress.Step(Job, $"{competition.Name} {season.Label}", i, leagueSeasons.Count);

            var seasonMatches = played[season.Id].ToList();
            var byId = seasonMatches.ToDictionary(m => m.Id);
            foreach (var preview in PreviewChecks.Of(seasonMatches))
            {
                var match = byId[preview.MatchId];
                var forecast = new PreviewForecast(preview.Odds.Pick, preview.Odds.PickProbability, preview.Odds.MostLikelyScore);
                kept.Add(match.Id);
                leaguesCounted.Add(competition.Id);

                if (!stored.TryGetValue(match.Id, out var check))
                {
                    check = MatchPreviewCheck.For(match, competition.Id, forecast, now);
                    checks.Add(check);
                    added++;
                    Touch(season.Id, match.Matchday);
                }
                else if (check.Refresh(match, competition.Id, forecast, now))
                {
                    changed++;
                    Touch(season.Id, match.Matchday);
                }

                if (!currentSeasons.Contains(season.Id)) continue;
                currentMatches++;
                currentHits += check.Hit ? 1 : 0;
            }
        }

        var removed = 0;
        foreach (var check in stored.Values.Where(c => !kept.Contains(c.MatchId)))
        {
            checks.Remove(check);
            removed++;
            if (bySeason.ContainsKey(check.SeasonId)) Touch(check.SeasonId, check.Matchday);
        }

        if (added + changed + removed > 0) await unitOfWork.SaveChangesAsync(cancellationToken);
        progress.Step(Job, null, leagueSeasons.Count, leagueSeasons.Count);

        var changes = leagueSeasons
            .Where(x => touched.ContainsKey(x.Season.Id))
            .Select(x =>
            {
                var days = touched[x.Season.Id];
                return new PreviewLeagueChange(x.Competition.Id, x.Competition.Name, x.Season.Label, currentSeasons.Contains(x.Season.Id), days.Keys.ToList(), days.Values.Sum());
            })
            .ToList();
        foreach (var change in changes)
            progress.Event(Job,
                $"{change.League}{(change.CurrentSeason ? "" : $" {change.SeasonLabel}")}: {PreviewAccuracyRefreshed.MatchdayRanges(change.Matchdays)} ({change.Matches} {(change.Matches == 1 ? "partido" : "partidos")})",
                JobEventTone.Success);

        return new PreviewAccuracyRefreshed(kept.Count, leaguesCounted.Count, added, changed, removed, changes, current?.Label, currentMatches, currentHits);
    }

    private sealed record LeagueSeason(Competition Competition, Season Season);
}
