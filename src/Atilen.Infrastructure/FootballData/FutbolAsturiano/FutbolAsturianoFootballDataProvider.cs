using System.Globalization;
using System.Net;
using System.Text.Json;
using Atilen.Application.Abstractions.FootballData;
using Atilen.Domain.Competitions;
using Atilen.Domain.Matches;
using Atilen.Domain.Players;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Atilen.Infrastructure.FootballData.FutbolAsturiano;

internal sealed partial class FutbolAsturianoFootballDataProvider(
    HttpClient http,
    IOptions<FootballDataOptions> options,
    TimeProvider clock,
    ILogger<FutbolAsturianoFootballDataProvider> logger) : IFootballDataProvider
{
    private const int MaxRetries = 3;
    private const int MaxBlockExtensions = 20;
    private const int ReportBatch = 20;
    private const string TeamFields = "_fields=id,slug,title,abbreviation,featured_media,_embedded,_links&_embed=wp:featuredmedia";

    private static readonly TimeSpan RefreshBehind = TimeSpan.FromDays(2);

    private static readonly TimeSpan LiveWindow = TimeSpan.FromHours(3);

    // En la jornada, un partido oculto solo se relee cuando ya ha empezado (o empieza en estas horas) y aún no tiene
    // resultado: releer cada hora los de dentro de varios días no aporta nada (la pasada completa corrige sus fechas).
    private static readonly TimeSpan HiddenRoundLookAhead = TimeSpan.FromHours(6);

    private readonly FutbolAsturianoOptions _settings = options.Value.FutbolAsturiano;
    private readonly Dictionary<string, Paged> _eventsByLeague = [];
    private readonly Dictionary<string, List<JsonElement>> _teamsByLeague = [];
    private readonly Dictionary<string, List<TeamSnapshot>> _extraTeamsByLeague = [];
    private readonly Dictionary<string, int> _teamIdBySlug = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _unknownSlugs = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<int, EventPage?> _eventPages = [];
    private readonly Dictionary<string, string> _leagueNames = [];
    private DateTimeOffset _lastRequestAt = DateTimeOffset.MinValue;
    private MatchWindow? _window;

    private (int Id, string Label)? _season;
    private string? _seasonOverride;
    private TimeZoneInfo? _timeZone;
    private Dictionary<int, string>? _venues;
    private Dictionary<int, Position?>? _positions;
    private List<JsonElement>? _tables;
    private ILookup<int, JsonElement>? _playersByTeam;

    public string ProviderName => FootballDataOptions.FutbolAsturianoProvider;

    private TimeZoneInfo SiteTimeZone => _timeZone ??= SiteClock.Resolve(_settings.TimeZone);

    public async Task<IReadOnlyList<CompetitionSnapshot>> GetCompetitionsAsync(CancellationToken cancellationToken)
    {
        var season = await ResolveSeasonAsync(cancellationToken);
        var (startsOn, endsOn) = SeasonDates(season.Label);

        var leagues = (await GetPagedAsync("wp/v2/sp_league?_fields=id,name,slug", cancellationToken)).Items;
        var result = new List<CompetitionSnapshot>();

        foreach (var league in leagues)
        {
            var id = Json.GetInt(league, "id") ?? 0;
            var name = Json.GetString(league, "name") ?? string.Empty;
            if (id == 0 || name.Length == 0) continue;

            var externalId = id.ToString(CultureInfo.InvariantCulture);
            _leagueNames[externalId] = WebUtility.HtmlDecode(name);

            var info = LeagueClassifier.Classify(name);
            if (!IsIncluded(id, info.Level)) continue;

            result.Add(new CompetitionSnapshot(
                externalId, info.DisplayName, info.Category, info.Level, info.Tier, info.Group,
                _settings.Region, season.Id.ToString(CultureInfo.InvariantCulture), season.Label, startsOn, endsOn));
        }

        logger.LogInformation("futbolasturiano.es: {Count} ligas seleccionadas de {Total} para la temporada {Season}",
            result.Count, leagues.Count, season.Label);

        return result;
    }

    public async Task<IReadOnlyList<TeamSnapshot>> GetTeamsAsync(string competitionExternalId, CancellationToken cancellationToken)
    {
        var teams = (await GetLeagueTeamItemsAsync(competitionExternalId, cancellationToken))
            .Select(SportsPressItems.ToTeam).OfType<TeamSnapshot>().ToList();

        // Equipos que juegan partidos de la liga pero que la web no ha etiquetado en ella: se recuperan por id.
        var known = teams.Select(t => t.ExternalId).ToHashSet();
        var missing = (await GetEventsAsync(competitionExternalId, _window, cancellationToken)).Items
            .SelectMany(e => Json.GetIntArray(e, "teams"))
            .Select(id => id.ToString(CultureInfo.InvariantCulture))
            .Where(id => !known.Contains(id))
            .Distinct()
            .ToList();

        if (missing.Count > 0)
        {
            logger.LogInformation("futbolasturiano.es: {Count} equipos de la liga {League} no están etiquetados en ella; se recuperan por id ({Ids})",
                missing.Count, competitionExternalId, string.Join(",", missing));

            foreach (var chunk in missing.Chunk(_settings.PageSize))
            {
                var extra = (await GetPagedAsync($"wp/v2/sp_team?include={string.Join(',', chunk)}&{TeamFields}", cancellationToken)).Items;
                RegisterSlugs(extra);
                teams.AddRange(extra.Select(SportsPressItems.ToTeam).OfType<TeamSnapshot>());
            }
        }

        // Equipos que solo aparecen en partidos ocultos por la API (leídos de su página): se localizaron por su slug.
        if (_extraTeamsByLeague.TryGetValue(competitionExternalId, out var hiddenOnly))
        {
            known = teams.Select(t => t.ExternalId).ToHashSet();
            teams.AddRange(hiddenOnly.Where(t => known.Add(t.ExternalId)));
        }

        return teams;
    }

    public async Task<IReadOnlyList<MatchSnapshot>> GetMatchesAsync(
        string competitionExternalId,
        IReadOnlyCollection<MatchSnapshot> known,
        MatchWindow? window,
        CancellationToken cancellationToken)
    {
        _window = window;
        var venues = await GetVenuesAsync(cancellationToken);
        var events = await GetEventsAsync(competitionExternalId, window, cancellationToken);

        var matches = new List<MatchSnapshot>(events.Items.Count);
        var visible = new List<VisibleEvent>(events.Items.Count);

        foreach (var item in events.Items)
        {
            var id = Json.GetInt(item, "id");
            var teams = Json.GetIntArray(item, "teams");
            var matchday = Json.GetInt(item, "day");
            var kickoff = KickoffOf(item);

            if (id is not null) visible.Add(new VisibleEvent(id.Value, kickoff ?? DateTimeOffset.MaxValue));

            // La API se pide con un día de margen: aquí se deja exactamente la ventana (en hora de Madrid).
            if (window is not null && (kickoff is null || !window.Contains(LocalDay(kickoff.Value)))) continue;

            if (id is null || teams.Count < 2 || matchday is null or < 1 || kickoff is null)
            {
                logger.LogDebug("Evento {Id} ignorado: datos incompletos (equipos={Teams}, jornada={Day})", id, teams.Count, matchday);
                continue;
            }

            var home = teams[0];
            var away = teams[1];
            var homeGoals = Json.GetGoals(item, home);
            var awayGoals = Json.GetGoals(item, away);
            var hasScore = homeGoals is not null && awayGoals is not null;

            // Con marcador pero sin desenlace (win/draw/loss) y recién empezado: es el marcador en directo.
            var live = hasScore && !Json.HasOutcome(item, home) && kickoff.Value > clock.GetUtcNow() - LiveWindow;
            var played = hasScore && !live;

            var venueIds = Json.GetIntArray(item, "sp_venue");
            var venue = venueIds.Count > 0 && venues.TryGetValue(venueIds[0], out var venueName) ? venueName : null;

            matches.Add(new MatchSnapshot(
                id.Value.ToString(CultureInfo.InvariantCulture),
                matchday.Value,
                home.ToString(CultureInfo.InvariantCulture),
                away.ToString(CultureInfo.InvariantCulture),
                kickoff.Value,
                live ? MatchStatus.InProgress : played ? MatchStatus.Played : MatchStatus.Scheduled,
                played ? homeGoals : null,
                played ? awayGoals : null,
                venue));
        }

        if (_settings.RecoverHiddenEvents)
        {
            matches.AddRange(window is null
                ? await RecoverHiddenEventsAsync(competitionExternalId, visible, events.Total, known, cancellationToken)
                : await RefreshHiddenInWindowAsync(competitionExternalId, visible, known, window, cancellationToken));
        }

        return matches;
    }

    public async Task<IReadOnlyList<StandingSnapshot>> GetStandingsAsync(string competitionExternalId, CancellationToken cancellationToken)
    {
        var season = await ResolveSeasonAsync(cancellationToken);
        var leagueId = int.Parse(competitionExternalId, CultureInfo.InvariantCulture);

        var table = await TableAsync(leagueId, season.Id, cancellationToken);

        if (table.ValueKind != JsonValueKind.Object || !table.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Object)
        {
            logger.LogWarning("futbolasturiano.es: sin clasificación publicada para la liga {League} ({Season})", competitionExternalId, season.Label);
            return [];
        }

        var rows = new List<StandingSnapshot>();

        foreach (var row in data.EnumerateObject())
        {
            if (!int.TryParse(row.Name, NumberStyles.Integer, CultureInfo.InvariantCulture, out var teamId) || teamId == 0)
                continue; // "0" es la fila de cabeceras

            if (row.Value.ValueKind != JsonValueKind.Object) continue;

            var position = Json.GetInt(row.Value, "pos");
            if (position is null or < 1) continue;

            rows.Add(new StandingSnapshot(
                teamId.ToString(CultureInfo.InvariantCulture),
                position.Value,
                Json.GetInt(row.Value, "p") ?? 0,
                Json.GetInt(row.Value, "w") ?? 0,
                Json.GetInt(row.Value, "d") ?? 0,
                Json.GetInt(row.Value, "l") ?? 0,
                Json.GetInt(row.Value, "f") ?? 0,
                Json.GetInt(row.Value, "a") ?? 0,
                Json.GetInt(row.Value, "pts") ?? 0));
        }

        return rows.OrderBy(r => r.Position).ToList();
    }

    // La tabla de la liga en la temporada (la más reciente si hay varias).
    private async Task<JsonElement> TableAsync(int leagueId, int seasonId, CancellationToken cancellationToken)
    {
        _tables ??= (await GetPagedAsync("sportspress/v2/sp_table?_fields=id,title,modified,link,sp_league,sp_season,data", cancellationToken)).Items;
        return _tables
            .Where(t => Json.GetIntArray(t, "sp_league").Contains(leagueId) && Json.GetIntArray(t, "sp_season").Contains(seasonId))
            .OrderByDescending(t => Json.GetString(t, "modified"))
            .FirstOrDefault();
    }

    public async Task<IReadOnlyList<LeagueZoneData>?> GetLeagueZonesAsync(string competitionExternalId, CancellationToken cancellationToken)
    {
        if (!int.TryParse(competitionExternalId, NumberStyles.Integer, CultureInfo.InvariantCulture, out var leagueId)) return [];
        try
        {
            var season = await ResolveSeasonAsync(cancellationToken);
            var table = await TableAsync(leagueId, season.Id, cancellationToken);
            if (table.ValueKind != JsonValueKind.Object || Json.GetInt(table, "id") is not { } tableId
                || !Uri.TryCreate(Json.GetString(table, "link"), UriKind.Absolute, out var link))
                return [];

            using var response = await SendAsync(link.PathAndQuery, Expected.PageOf(tableId), allowNotFound: true, cancellationToken);
            if (response is null) return [];
            return LeagueTablePage.ParseZones(await response.Content.ReadAsStringAsync(cancellationToken), tableId);
        }
        catch (HttpRequestException ex)
        {
            logger.LogWarning(ex, "futbolasturiano.es: no se pudieron leer las plazas de la liga {League}", competitionExternalId);
            return null;
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("futbolasturiano.es: timeout leyendo las plazas de la liga {League}", competitionExternalId);
            return null;
        }
    }

    public async Task<IReadOnlyList<RosterEntrySnapshot>> GetRosterAsync(string teamExternalId, CancellationToken cancellationToken)
    {
        var teamId = int.Parse(teamExternalId, CultureInfo.InvariantCulture);
        var players = await GetPlayersByTeamAsync(cancellationToken);
        var positions = await GetPositionsAsync(cancellationToken);

        var roster = new List<RosterEntrySnapshot>();

        foreach (var player in players[teamId])
        {
            var name = Json.GetRenderedTitle(player);
            if (name.Length == 0) continue;

            var positionIds = Json.GetIntArray(player, "sp_position");
            var position = positionIds.Count > 0 && positions.TryGetValue(positionIds[0], out var mapped) ? mapped : null;

            // El «number» de la web no se guarda: es un dorsal fijo que no se mantiene (se repite entre compañeros); el
            // de cada partido está en las actas.
            roster.Add(new RosterEntrySnapshot(
                Json.GetInt(player, "id")?.ToString(CultureInfo.InvariantCulture),
                name,
                position));
        }

        return roster.OrderBy(r => r.FullName).ToList();
    }
}
