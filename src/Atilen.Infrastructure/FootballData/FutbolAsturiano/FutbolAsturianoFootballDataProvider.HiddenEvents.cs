using System.Globalization;
using Atilen.Application.Abstractions.FootballData;
using Atilen.Domain.Matches;
using Microsoft.Extensions.Logging;

namespace Atilen.Infrastructure.FootballData.FutbolAsturiano;

internal sealed partial class FutbolAsturianoFootballDataProvider
{
    // ---------------------------------------------------------------------------------------------
    // Partidos ocultos por la API: se leen de su página pública
    // ---------------------------------------------------------------------------------------------

    private async Task<List<MatchSnapshot>> RecoverHiddenEventsAsync(
        string competitionExternalId,
        IReadOnlyCollection<VisibleEvent> visible,
        int total,
        IReadOnlyCollection<MatchSnapshot> known,
        CancellationToken cancellationToken)
    {
        var plan = HiddenEventPlanner.Plan(
            visible, total, known, clock.GetUtcNow(),
            TimeSpan.FromDays(Math.Max(0, _settings.HiddenEventRefreshDays)), RefreshBehind);

        if (plan.Hidden <= 0) return [];

        var league = await GetLeagueNameAsync(competitionExternalId, cancellationToken);
        var season = await ResolveSeasonAsync(cancellationToken);
        var knownById = known.GroupBy(k => k.ExternalId).ToDictionary(g => g.Key, g => g.First());

        var recovered = new List<MatchSnapshot>(plan.Reused);
        var budget = Math.Max(0, _settings.HiddenEventPagesPerLeague);
        var downloaded = 0;
        var refreshed = 0;
        var foreign = 0;
        var nextId = plan.NextId;
        var extensions = 0;

        var queue = new Queue<int>(plan.Refresh.Concat(plan.Unknown));

        while (queue.Count > 0 && recovered.Count < plan.Hidden)
        {
            var id = queue.Dequeue();
            var externalId = id.ToString(CultureInfo.InvariantCulture);
            knownById.TryGetValue(externalId, out var previous);

            if (!_eventPages.TryGetValue(id, out var page))
            {
                if (downloaded >= budget)
                {
                    // Sin presupuesto: lo ya conocido se mantiene tal cual; lo nuevo queda para la próxima sincronización.
                    if (previous is not null) recovered.Add(previous);
                    continue;
                }

                var fetch = await FetchEventPageAsync(id, cancellationToken);
                downloaded++;

                if (fetch.Failed)
                {
                    if (previous is not null) recovered.Add(previous);
                    continue;
                }

                page = fetch.Page;
                _eventPages[id] = page;
            }

            if (page is null || !page.IsMatch || !page.BelongsTo(league, season.Label))
            {
                // No es un partido de esta liga (otro contenido u otra competición): el bloque se alarga un id.
                foreign++;
                if (extensions < MaxBlockExtensions)
                {
                    queue.Enqueue(nextId++);
                    extensions++;
                }

                continue;
            }

            var snapshot = await ToSnapshotAsync(id, page, competitionExternalId, cancellationToken);
            if (snapshot is null)
            {
                if (previous is not null) recovered.Add(previous);
                continue;
            }

            if (previous is not null) refreshed++;
            recovered.Add(snapshot);
        }

        var pending = plan.Hidden - recovered.Count;
        logger.LogInformation(
            "futbolasturiano.es: liga {League} ({Name}): {Hidden} partidos ocultos por la API; {Recovered} recuperados " +
            "({Downloaded} páginas leídas, {Refreshed} actualizados, {Reused} reutilizados, {Foreign} ajenos); {Pending} pendientes para la próxima sincronización",
            competitionExternalId, league, plan.Hidden, recovered.Count, downloaded, refreshed, plan.Reused.Count, foreign, Math.Max(0, pending));

        return recovered;
    }

    // Con una ventana de fechas no se ve el bloque entero de la liga, así que no se buscan partidos ocultos nuevos (eso
    // lo hace la pasada completa): solo se releen los ya guardados de esos días que la API no ha devuelto y que ya han
    // empezado o están a punto, sin resultado todavía.
    private async Task<List<MatchSnapshot>> RefreshHiddenInWindowAsync(
        string competitionExternalId,
        IReadOnlyCollection<VisibleEvent> visible,
        IReadOnlyCollection<MatchSnapshot> known,
        MatchWindow window,
        CancellationToken cancellationToken)
    {
        var returned = visible.Select(v => v.Id).ToHashSet();
        var hidden = known
            .Select(k => (Id: int.TryParse(k.ExternalId, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id) ? id : 0, Snapshot: k))
            .Where(k => k.Id > 0 && !returned.Contains(k.Id) && window.Contains(LocalDay(k.Snapshot.KickoffAt)))
            .ToList();
        var due = clock.GetUtcNow() + HiddenRoundLookAhead;
        var candidates = hidden
            .Where(k => k.Snapshot.Status != MatchStatus.Played && k.Snapshot.KickoffAt <= due)
            .OrderBy(k => k.Snapshot.KickoffAt)
            .ToList();

        if (candidates.Count == 0)
        {
            if (hidden.Count > 0)
                logger.LogInformation("futbolasturiano.es: liga {League}, {From}–{To}: {Hidden} partidos ocultos guardados en esas fechas; ninguno pendiente de resultado todavía",
                    competitionExternalId, window.From, window.To, hidden.Count);
            return [];
        }

        var league = await GetLeagueNameAsync(competitionExternalId, cancellationToken);
        var season = await ResolveSeasonAsync(cancellationToken);
        var budget = Math.Max(0, _settings.HiddenEventPagesPerLeague);
        var refreshed = new List<MatchSnapshot>();
        var downloaded = 0;

        foreach (var (id, _) in candidates)
        {
            if (downloaded >= budget) break;

            if (!_eventPages.TryGetValue(id, out var page))
            {
                var fetch = await FetchEventPageAsync(id, cancellationToken);
                downloaded++;
                if (fetch.Failed) continue;

                page = fetch.Page;
                _eventPages[id] = page;
            }

            if (page is null || !page.IsMatch || !page.BelongsTo(league, season.Label)) continue;
            if (await ToSnapshotAsync(id, page, competitionExternalId, cancellationToken) is { } snapshot) refreshed.Add(snapshot);
        }

        logger.LogInformation(
            "futbolasturiano.es: liga {League} ({Name}), {From}–{To}: {Hidden} partidos ocultos guardados en esas fechas, {Candidates} empezados o a punto sin resultado; {Refreshed} releídos ({Downloaded} páginas)",
            competitionExternalId, league, window.From, window.To, hidden.Count, candidates.Count, refreshed.Count, downloaded);

        return refreshed;
    }

    private DateOnly LocalDay(DateTimeOffset at) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(at, SiteTimeZone).DateTime);

    private async Task<MatchSnapshot?> ToSnapshotAsync(int id, EventPage page, string competitionExternalId, CancellationToken cancellationToken)
    {
        var home = await TeamIdBySlugAsync(page.HomeTeamSlug!, competitionExternalId, cancellationToken);
        var away = await TeamIdBySlugAsync(page.AwayTeamSlug!, competitionExternalId, cancellationToken);

        if (home is null || away is null || home == away)
        {
            logger.LogWarning("futbolasturiano.es: partido oculto {Id} ignorado: equipos no identificados ({Home} vs {Away})",
                id, page.HomeTeamSlug, page.AwayTeamSlug);
            return null;
        }

        return new MatchSnapshot(
            id.ToString(CultureInfo.InvariantCulture),
            page.Matchday!.Value,
            home.Value.ToString(CultureInfo.InvariantCulture),
            away.Value.ToString(CultureInfo.InvariantCulture),
            SiteClock.ToUtc(page.LocalKickoff!.Value, SiteTimeZone),
            page.Live ? MatchStatus.InProgress : page.Played ? MatchStatus.Played : MatchStatus.Scheduled,
            page.Played ? page.HomeGoals : null,
            page.Played ? page.AwayGoals : null,
            page.Venue);
    }

    private async Task<int?> TeamIdBySlugAsync(string slug, string competitionExternalId, CancellationToken cancellationToken)
    {
        await GetLeagueTeamItemsAsync(competitionExternalId, cancellationToken);
        if (_teamIdBySlug.TryGetValue(slug, out var id)) return id;
        if (_unknownSlugs.Contains(slug)) return null;

        var found = (await GetPagedAsync($"wp/v2/sp_team?slug={Uri.EscapeDataString(slug)}&{TeamFields}", cancellationToken)).Items;
        RegisterSlugs(found);

        var extra = _extraTeamsByLeague.TryGetValue(competitionExternalId, out var list) ? list : _extraTeamsByLeague[competitionExternalId] = [];
        extra.AddRange(found.Select(SportsPressItems.ToTeam).OfType<TeamSnapshot>());

        if (_teamIdBySlug.TryGetValue(slug, out id)) return id;

        _unknownSlugs.Add(slug);
        return null;
    }
}
