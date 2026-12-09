using System.ComponentModel;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Application.Competitions;
using Atilen.Application.Matches;
using Atilen.Application.Seasons;
using Atilen.Domain.Competitions;
using Atilen.Domain.Matches;
using Atilen.Domain.Teams;

namespace Atilen.Application.Stats.PreviewAccuracy;

public sealed record PreviewTallyDto(
    [property: Description("Partidos jugados con su previa.")]
    int Matches,
    [property: Description("La previa acertó: acabó como daba por más probable (victoria local, empate o victoria visitante).")]
    int Hits,
    [property: Description("La previa falló.")]
    int Misses,
    [property: Description("Además del ganador, acertó el resultado exacto más probable.")]
    int ExactScores,
    [property: Description("Partidos que ganó el local: los que se acertarían dando siempre por ganador al local.")]
    int HomeWins,
    [property: Description("Partidos que acabaron en empate.")]
    int Draws)
{
    internal static PreviewTallyDto Of(IReadOnlyCollection<MatchPreviewCheck> checks)
    {
        var hits = checks.Count(c => c.Hit);
        return new PreviewTallyDto(
            checks.Count, hits, checks.Count - hits, checks.Count(c => c.ExactScore),
            checks.Count(c => c.Result == PreviewPick.Home), checks.Count(c => c.Result == PreviewPick.Draw));
    }
}

public sealed record PreviewLeagueTallyDto(Guid CompetitionId, string Name, TerritoryDto Territory, PreviewTallyDto Tally);

public sealed record PreviewMatchdayTallyDto(int Matchday, PreviewTallyDto Tally);

public sealed record PreviewConfidenceDto(
    [property: Description("Probabilidad que la previa daba a su resultado, desde (incluida, en %)...")]
    int FromPercent,
    [property: Description("...hasta (sin incluir, en %); null = hasta el 100 %.")]
    int? ToPercent,
    [property: Description("Probabilidad media (0-1) que daba la previa en el tramo: si está bien medida, se parece a lo que acierta.")]
    double AverageProbability,
    PreviewTallyDto Tally);

public sealed record PreviewCheckDto(
    Guid MatchId,
    int Matchday,
    DateTimeOffset KickoffAt,
    TeamRefDto HomeTeam,
    TeamRefDto AwayTeam,
    int HomeGoals,
    int AwayGoals,
    [property: Description("Lo que daba la previa: Home, Draw o Away.")]
    PreviewPick Pick,
    [property: Description("Probabilidad (0-1) que la previa daba a ese resultado.")]
    double PickProbability,
    string MostLikelyScore,
    bool Hit,
    bool ExactScore);

public sealed record PreviewCompetitionAccuracyDto(
    Guid CompetitionId,
    string Name,
    PreviewTallyDto Tally,
    IReadOnlyList<PreviewMatchdayTallyDto> Matchdays,
    [property: Description("Jornadas con partidos jugados, de la última a la primera.")]
    IReadOnlyList<int> PlayedMatchdays,
    [property: Description("Jornada de la lista de partidos: la pedida o, sin ella, la última con partidos jugados.")]
    int? Matchday,
    [property: Description("Los partidos jugados de esa jornada con lo que daba la previa, por fecha.")]
    IReadOnlyList<PreviewCheckDto> Matches);

public sealed record PreviewTeamAccuracyDto(
    TeamRefDto Team,
    [property: Description("Liga en la que jugó esos partidos.")]
    Guid CompetitionId,
    string CompetitionName,
    PreviewTallyDto Tally,
    [property: Description("Sus partidos jugados con lo que daba la previa, jornada a jornada (de la primera a la última).")]
    IReadOnlyList<PreviewCheckDto> Matches);

public sealed record PreviewAccuracyDto(
    [property: Description("Temporada elegida (X-Season).")]
    string? SeasonLabel,
    [property: Description("Todas las ligas de la temporada.")]
    PreviewTallyDto Total,
    [property: Description("Cada liga, en el orden de la app.")]
    IReadOnlyList<PreviewLeagueTallyDto> Leagues,
    [property: Description("Todas las ligas juntas, por número de jornada.")]
    IReadOnlyList<PreviewMatchdayTallyDto> Matchdays,
    [property: Description("Todas las ligas juntas, según lo clara que veía la previa su resultado.")]
    IReadOnlyList<PreviewConfidenceDto> Confidence,
    [property: Description("La liga pedida (competitionId); null sin ella o si no se jugó en la temporada elegida.")]
    PreviewCompetitionAccuracyDto? Competition,
    [property: Description("Los equipos pedidos (teamId) con partidos jugados en la temporada elegida, en el orden pedido: uno por liga en la que jugaron.")]
    IReadOnlyList<PreviewTeamAccuracyDto> Teams);

public sealed record GetPreviewAccuracyQuery(Guid? CompetitionId, int? Matchday, IReadOnlyList<Guid>? TeamIds = null) : IQuery<PreviewAccuracyDto>;

// Se lee de lo que guarda el trabajo «Aciertos de la previa» (RefreshPreviewAccuracyHandler), que lo pone al día en cuanto
// llegan resultados: aquí solo se cuenta.
internal sealed class GetPreviewAccuracyHandler(
    ICompetitionStore competitions,
    ITerritoryStore territories,
    IMatchPreviewCheckStore checks,
    ITeamStore teams,
    ISeasonContext seasons,
    PublicDataCache cache) : IQueryHandler<GetPreviewAccuracyQuery, PreviewAccuracyDto>
{
    // Tramos de la probabilidad que la previa daba a su resultado, en %, de cada límite al siguiente (el último, hasta el
    // 100): cuanto más clara la veía, más debería acertar, y una previa bien medida acierta en cada tramo más o menos lo
    // que decía (del 50 al 60 %, la mitad y algo más).
    private static readonly int[] ConfidenceBounds = [0, 40, 50, 60, 70];

    // Los equipos de un club caben de sobra; más que esto no es «tus equipos».
    public const int MaxTeams = 40;

    public async Task<PreviewAccuracyDto> Handle(GetPreviewAccuracyQuery query, CancellationToken cancellationToken)
    {
        var year = await seasons.SelectedAsync(cancellationToken);
        var snapshot = await cache.GetAsync(
            $"preview-accuracy:{year?.Id}", [PublicTags.Structure, PublicTags.PreviewAccuracy], ct => LoadAsync(year, ct), cancellationToken);

        var all = snapshot.Leagues.SelectMany(l => l.Checks).ToList();
        var league = query.CompetitionId is { } id ? snapshot.Leagues.FirstOrDefault(l => l.CompetitionId == id) : null;

        return new PreviewAccuracyDto(
            snapshot.SeasonLabel,
            PreviewTallyDto.Of(all),
            snapshot.Leagues.Select(l => new PreviewLeagueTallyDto(l.CompetitionId, l.Name, l.Territory, PreviewTallyDto.Of(l.Checks))).ToList(),
            ByMatchday(all),
            Confidence(all),
            league is null ? null : Detail(league, query.Matchday, snapshot.Teams),
            Teams(snapshot, query.TeamIds));
    }

    // Lo de cada equipo pedido (los tuyos: «Tu club» y «Tu equipo»), una entrada por liga en la que jugó, en el orden pedido.
    private static List<PreviewTeamAccuracyDto> Teams(Snapshot snapshot, IReadOnlyList<Guid>? wanted)
    {
        if (wanted is not { Count: > 0 }) return [];
        return wanted.Distinct().Take(MaxTeams)
            .SelectMany(teamId => snapshot.ByTeam[teamId]
                .GroupBy(x => x.League)
                .Select(g =>
                {
                    var played = g.Select(x => x.Check).OrderBy(c => c.KickoffAt).ToList();
                    return new PreviewTeamAccuracyDto(
                        snapshot.Teams[teamId], g.Key.CompetitionId, g.Key.Name, PreviewTallyDto.Of(played),
                        played.Select(c => Row(c, snapshot.Teams)).ToList());
                }))
            .ToList();
    }

    private static PreviewCheckDto Row(MatchPreviewCheck c, IReadOnlyDictionary<Guid, TeamRefDto> teamRefs) =>
        new(c.MatchId, c.Matchday, c.KickoffAt, teamRefs[c.HomeTeamId], teamRefs[c.AwayTeamId],
            c.HomeGoals, c.AwayGoals, c.Pick, c.PickProbability, c.MostLikelyScore, c.Hit, c.ExactScore);

    private static List<PreviewMatchdayTallyDto> ByMatchday(IEnumerable<MatchPreviewCheck> checks) =>
        checks.GroupBy(c => c.Matchday).OrderBy(g => g.Key).Select(g => new PreviewMatchdayTallyDto(g.Key, PreviewTallyDto.Of(g.ToList()))).ToList();

    private static List<PreviewConfidenceDto> Confidence(IReadOnlyCollection<MatchPreviewCheck> checks)
    {
        return ConfidenceBounds.Select((from, i) =>
        {
            int? to = i + 1 < ConfidenceBounds.Length ? ConfidenceBounds[i + 1] : null;
            // En milésimas, como llega redondeada: 0,45 × 100 no da justo 45 en coma flotante.
            var inside = checks.Where(c => PerMille(c) >= from * 10 && (to is null || PerMille(c) < to * 10)).ToList();
            var average = inside.Count == 0 ? 0 : Math.Round(inside.Average(c => c.PickProbability), 3);
            return new PreviewConfidenceDto(from, to, average, PreviewTallyDto.Of(inside));
        }).ToList();
    }

    private static int PerMille(MatchPreviewCheck check) => (int)Math.Round(check.PickProbability * 1000);

    private static PreviewCompetitionAccuracyDto Detail(LeagueChecks league, int? wanted, IReadOnlyDictionary<Guid, TeamRefDto> teamRefs)
    {
        var playedMatchdays = league.Checks.Select(c => c.Matchday).Distinct().OrderDescending().ToList();
        int? matchday = wanted is { } w && playedMatchdays.Contains(w) ? w : playedMatchdays.Count > 0 ? playedMatchdays[0] : null;
        var rows = league.Checks
            .Where(c => c.Matchday == matchday)
            .OrderBy(c => c.KickoffAt)
            .ThenBy(c => teamRefs[c.HomeTeamId].Name, StringComparer.CurrentCulture)
            .Select(c => Row(c, teamRefs))
            .ToList();
        return new PreviewCompetitionAccuracyDto(
            league.CompetitionId, league.Name, PreviewTallyDto.Of(league.Checks), ByMatchday(league.Checks), playedMatchdays, matchday, rows);
    }

    private async Task<Snapshot> LoadAsync(SeasonYear? year, CancellationToken cancellationToken)
    {
        var all = await competitions.GetAllAsync(cancellationToken);
        var territoryMap = (await territories.GetAllAsync(cancellationToken)).ToDictionary(t => t.Id);

        var picked = all
            .OrderBy(c => c.SortOrder).ThenBy(c => c.Name)
            .Select(c => (Competition: c, Season: Resolvers.SeasonFor(c, year)))
            .Where(x => x.Season is not null)
            .ToList();
        var stored = (await checks.GetBySeasonsAsync(picked.Select(x => x.Season!.Id), cancellationToken)).ToLookup(c => c.SeasonId);

        var leagues = new List<LeagueChecks>();
        var labels = new HashSet<string>();
        foreach (var (competition, season) in picked)
        {
            var seasonChecks = stored[season!.Id].ToList();
            if (seasonChecks.Count == 0) continue;
            labels.Add(season.Label);
            leagues.Add(new LeagueChecks(competition.Id, competition.Name, TerritoryDto.Of(competition.TerritoryId, territoryMap), seasonChecks));
        }

        var teamIds = leagues.SelectMany(l => l.Checks).SelectMany(c => new[] { c.HomeTeamId, c.AwayTeamId }).Distinct().ToList();
        var teamMap = (await teams.GetByIdsAsync(teamIds, cancellationToken)).ToDictionary(t => t.Id);
        var teamRefs = teamIds.ToDictionary(id => id, id => MatchMapper.Ref(id, teamMap));
        var byTeam = leagues
            .SelectMany(l => l.Checks.SelectMany(c => new[] { (TeamId: c.HomeTeamId, Entry: new TeamCheck(l, c)), (TeamId: c.AwayTeamId, Entry: new TeamCheck(l, c)) }))
            .ToLookup(x => x.TeamId, x => x.Entry);
        return new Snapshot(year?.Label ?? (labels.Count == 1 ? labels.First() : null), leagues, teamRefs, byTeam);
    }

    // Cacheada por temporada: lo de un equipo sale del índice sin recorrer todas las ligas en cada petición.
    private sealed record Snapshot(
        string? SeasonLabel, IReadOnlyList<LeagueChecks> Leagues, IReadOnlyDictionary<Guid, TeamRefDto> Teams, ILookup<Guid, TeamCheck> ByTeam);

    private sealed record TeamCheck(LeagueChecks League, MatchPreviewCheck Check);

    private sealed record LeagueChecks(Guid CompetitionId, string Name, TerritoryDto Territory, IReadOnlyList<MatchPreviewCheck> Checks);
}
