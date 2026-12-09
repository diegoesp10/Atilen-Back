using System.Net;
using System.Text.Json;
using Atilen.Application.Abstractions.FootballData;
using Atilen.Domain.Competitions;
using Atilen.Domain.Players;
using Microsoft.Extensions.Logging;

namespace Atilen.Infrastructure.FootballData.FutbolAsturiano;

internal sealed partial class FutbolAsturianoFootballDataProvider
{
    // ---------------------------------------------------------------------------------------------
    // Catálogos cacheados por sincronización
    // ---------------------------------------------------------------------------------------------

    private DateTimeOffset? KickoffOf(JsonElement item)
    {
        // "date" es la fecha real (hora peninsular); "date_gmt" se queda a veces con la fecha provisional del calendario.
        var local = Json.GetLocalDateTime(item, "date");
        return local is not null ? SiteClock.ToUtc(local.Value, SiteTimeZone) : Json.GetUtcDate(item, "date_gmt");
    }

    private void RegisterSlugs(IEnumerable<JsonElement> teams)
    {
        foreach (var team in teams)
        {
            var id = Json.GetInt(team, "id");
            var slug = Json.GetString(team, "slug");
            if (id is > 0 && !string.IsNullOrWhiteSpace(slug))
                _teamIdBySlug[slug] = id.Value;
        }
    }

    private async Task<string> GetLeagueNameAsync(string competitionExternalId, CancellationToken cancellationToken)
    {
        if (_leagueNames.TryGetValue(competitionExternalId, out var name)) return name;

        using var response = await SendAsync($"wp/v2/sp_league/{competitionExternalId}?_fields=id,name", Expected.Data, allowNotFound: false, cancellationToken);
        await using var stream = await response!.Content.ReadAsStreamAsync(cancellationToken);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);

        name = WebUtility.HtmlDecode(Json.GetString(document.RootElement, "name") ?? string.Empty);
        _leagueNames[competitionExternalId] = name;
        return name;
    }

    private async Task<List<JsonElement>> GetLeagueTeamItemsAsync(string competitionExternalId, CancellationToken cancellationToken)
    {
        if (_teamsByLeague.TryGetValue(competitionExternalId, out var cached)) return cached;

        var season = await ResolveSeasonAsync(cancellationToken);
        var items = (await GetPagedAsync(
            $"wp/v2/sp_team?sp_league={competitionExternalId}&sp_season={season.Id}&{TeamFields}",
            cancellationToken)).Items;

        RegisterSlugs(items);
        _teamsByLeague[competitionExternalId] = items;
        return items;
    }

    // Una sincronización trabaja con una sola ventana (o ninguna): la primera lectura de cada liga se reutiliza.
    private async Task<Paged> GetEventsAsync(string competitionExternalId, MatchWindow? window, CancellationToken cancellationToken)
    {
        if (_eventsByLeague.TryGetValue(competitionExternalId, out var cached)) return cached;

        var season = await ResolveSeasonAsync(cancellationToken);

        // after/before filtran por "date" (hora de Madrid); se pide un día de margen a cada lado y se recorta después.
        var dates = window is null
            ? string.Empty
            : $"&after={window.From.AddDays(-1):yyyy-MM-dd}T00:00:00&before={window.To.AddDays(2):yyyy-MM-dd}T00:00:00";

        // Orden por id (único y estable): con orderby=date los partidos que comparten fecha cambian de página entre
        // peticiones y la paginación devuelve algunos repetidos y se salta otros.
        var events = await GetPagedAsync(
            $"wp/v2/sp_event?sp_league={competitionExternalId}&sp_season={season.Id}{dates}&orderby=id&order=asc&_fields=id,date,date_gmt,day,teams,results,sp_venue",
            cancellationToken);

        var distinct = events.Items
            .GroupBy(e => Json.GetInt(e, "id") ?? 0)
            .Select(g => g.First())
            .ToList();

        if (distinct.Count < events.Items.Count)
            logger.LogWarning("futbolasturiano.es: la API devolvió {Duplicates} partidos repetidos en la liga {League}; se descartan",
                events.Items.Count - distinct.Count, competitionExternalId);

        var result = events with { Items = distinct };
        _eventsByLeague[competitionExternalId] = result;
        return result;
    }

    public void UseSeason(string seasonLabel)
    {
        if (_season is not null) throw new InvalidOperationException("La temporada se elige antes de la primera llamada.");
        _seasonOverride = seasonLabel.Trim();
    }

    private async Task<(int Id, string Label)> ResolveSeasonAsync(CancellationToken cancellationToken)
    {
        if (_season is { } cached) return cached;

        var seasons = (await GetPagedAsync("wp/v2/sp_season?hide_empty=false&_fields=id,name", cancellationToken)).Items;
        var candidates = seasons
            .Select(s => (Id: Json.GetInt(s, "id") ?? 0, Label: Json.GetString(s, "name") ?? string.Empty))
            .Where(s => s.Id > 0 && s.Label.Length > 0)
            .ToList();

        if (candidates.Count == 0)
            throw new InvalidOperationException("futbolasturiano.es no publica ninguna temporada (sp_season).");

        // «2025/2026», «2025-2026» y «2025/26» son la misma temporada.
        var wanted = _seasonOverride ?? _settings.Season;
        var chosen = string.IsNullOrWhiteSpace(wanted)
            ? candidates.OrderByDescending(s => s.Label, StringComparer.Ordinal).First()
            : candidates.FirstOrDefault(s => SportsPressItems.SeasonKey(s.Label) == SportsPressItems.SeasonKey(wanted));

        if (chosen.Id == 0)
            throw new InvalidOperationException(
                $"La temporada '{wanted}' no existe en futbolasturiano.es. Disponibles: {string.Join(", ", candidates.Select(c => c.Label))}");

        _season = chosen;
        return chosen;
    }

    private async Task<Dictionary<int, string>> GetVenuesAsync(CancellationToken cancellationToken)
    {
        if (_venues is not null) return _venues;

        var venues = (await GetPagedAsync("wp/v2/sp_venue?hide_empty=false&_fields=id,name", cancellationToken)).Items;
        _venues = venues
            .Select(v => (Id: Json.GetInt(v, "id") ?? 0, Name: WebUtility.HtmlDecode(Json.GetString(v, "name") ?? string.Empty)))
            .Where(v => v.Id > 0 && v.Name.Length > 0)
            .ToDictionary(v => v.Id, v => v.Name);

        return _venues;
    }

    private async Task<Dictionary<int, Position?>> GetPositionsAsync(CancellationToken cancellationToken)
    {
        if (_positions is not null) return _positions;

        var positions = (await GetPagedAsync("wp/v2/sp_position?hide_empty=false&_fields=id,name", cancellationToken)).Items;
        _positions = positions
            .Select(p => (Id: Json.GetInt(p, "id") ?? 0, Name: Json.GetString(p, "name") ?? string.Empty))
            .Where(p => p.Id > 0)
            .ToDictionary(p => p.Id, p => SportsPressItems.MapPosition(p.Name));

        return _positions;
    }

    private async Task<ILookup<int, JsonElement>> GetPlayersByTeamAsync(CancellationToken cancellationToken)
    {
        if (_playersByTeam is not null) return _playersByTeam;

        var players = (await GetPagedAsync("wp/v2/sp_player?_fields=id,title,number,sp_position,current_teams", cancellationToken)).Items;

        _playersByTeam = players
            .SelectMany(p => Json.GetIntArray(p, "current_teams").Select(teamId => (TeamId: teamId, Player: p)))
            .ToLookup(x => x.TeamId, x => x.Player);

        logger.LogInformation("futbolasturiano.es: catálogo de jugadores descargado ({Count} fichas)", players.Count);
        return _playersByTeam;
    }

    private bool IsIncluded(int leagueId, CompetitionLevel level)
    {
        if (_settings.ExcludeLeagueIds.Contains(leagueId)) return false;
        if (_settings.IncludeLeagueIds.Contains(leagueId)) return true;

        return level switch
        {
            CompetitionLevel.Professional => _settings.IncludeProfessional,
            CompetitionLevel.National => _settings.IncludeNational,
            CompetitionLevel.Regional => _settings.IncludeRegional,
            CompetitionLevel.Cup => _settings.IncludeCups,
            CompetitionLevel.Youth => _settings.IncludeYouth,
            _ => false,
        };
    }

    private (DateOnly StartsOn, DateOnly EndsOn) SeasonDates(string label)
    {
        var parts = label.Split('/', '-');
        var startYear = parts.Length > 0 && int.TryParse(parts[0], out var y) ? y : DateTime.UtcNow.Year;
        var endYear = parts.Length > 1 && int.TryParse(parts[1], out var y2) ? (y2 < 100 ? 2000 + y2 : y2) : startYear + 1;

        var startMonth = Math.Clamp(_settings.SeasonStartMonth, 1, 12);
        var endMonth = Math.Clamp(_settings.SeasonEndMonth, 1, 12);

        return (new DateOnly(startYear, startMonth, 1), new DateOnly(endYear, endMonth, DateTime.DaysInMonth(endYear, endMonth)));
    }
}
