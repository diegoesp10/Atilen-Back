using System.Globalization;
using Atilen.Application.Common;
using Atilen.Application.Grounds;
using Atilen.Application.Matches;
using Atilen.Application.Squads.Injuries;
using Atilen.Domain.Alerts;
using Atilen.Domain.Clubs;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Grounds;
using Atilen.Domain.Matches;
using Atilen.Domain.Squads;
using Atilen.Domain.Teams;
using Atilen.Domain.Trainings;

namespace Atilen.Application.Trainings;

internal static class CallUps
{
    private static readonly CultureInfo Spanish = CultureInfo.GetCultureInfo("es-ES");

    // Las lesiones del propio jugador, con su detalle: el resto de la plantilla no le toca.
    public static async Task<InjuryView> OwnInjuriesAsync(Squad squad, SquadPlayer entry, IInjuryStore injuries, DateOnly today, CancellationToken cancellationToken)
    {
        var own = (await injuries.GetBySquadAsync(squad.Id, cancellationToken)).Where(i => i.SquadPlayerId == entry.Id).ToList();
        return own.Count == 0 ? InjuryView.None : new InjuryView(new InjuryCalendar(own), id => id == entry.Id, today);
    }

    public static async Task<Match> MatchOfSquadAsync(Squad squad, Guid matchId, IMatchStore matches, CancellationToken cancellationToken)
    {
        var match = await matches.GetByIdAsync(matchId, cancellationToken)
            ?? throw new NotFoundException(ErrorCode.MatchNotFound, matchId);
        if (match.SeasonId != squad.SeasonId || !match.Involves(squad.TeamId))
            throw new ConflictException(ErrorCode.CallUpMatchNotOfSquad);
        return match;
    }

    // El partido cuya convocatoria toca preparar: el primero del equipo que aún no ha empezado, porque al empezar se cierra
    // (los aplazados sin fecha nueva no cuentan). El frontal aplica la misma regla a la lista de partidos.
    public static Match? NextToCallUp(IEnumerable<Match> season, DateTimeOffset now) => season
        .Where(m => m.Status == MatchStatus.Scheduled && m.KickoffAt > now)
        .MinBy(m => m.KickoffAt);

    public static async Task<MatchDto> MatchDtoAsync(Match match, ITeamStore teams, CancellationToken cancellationToken)
    {
        var map = (await teams.GetByIdsAsync([match.HomeTeamId, match.AwayTeamId], cancellationToken)).ToDictionary(t => t.Id);
        return MatchMapper.ToDto(match, map);
    }

    public static string Fixture(MatchDto match) => $"{match.HomeTeam.Name} - {match.AwayTeam.Name}";

    // El sitio de la cita tal como se lee: el campo elegido (con su localidad) o lo escrito a mano.
    public static string? PlaceOf(MatchCallUp callUp, Ground? ground) =>
        ground is not null ? (ground.Locality is { } locality ? $"{ground.Name} ({locality})" : ground.Name) : callUp.MeetPlace;

    // Campo de la cita: si ya no está en la temporada (no debería), se busca por su Id.
    public static async Task<Ground?> MeetGroundAsync(MatchCallUp? callUp, SeasonGrounds season, IGroundStore grounds, CancellationToken cancellationToken) =>
        callUp?.MeetGroundId is not { } id ? null : season.Find(id) ?? await grounds.GetByIdAsync(id, cancellationToken);

    public static async Task<MatchCallUpDto> DetailAsync(
        MatchCallUp? callUp, Squad squad, Match match, MatchDto dto, bool canEdit, Guid? viewer, DateTimeOffset now,
        IGroundStore grounds, ITeamStore teams, InjuryView injuries, SuspensionCalendar suspensions, CancellationToken cancellationToken, int? suggestedSize = null,
        bool isNext = false, bool seesAll = false)
    {
        var season = await SeasonGrounds.LoadAsync(grounds, squad.SeasonId, cancellationToken);
        var meet = await MeetGroundAsync(callUp, season, grounds, cancellationToken);
        var matchGround = season.OfMatch(match);
        var teamIds = new[] { meet, matchGround }.OfType<Ground>().SelectMany(g => season.HomeTeamsOf(g.Id)).Distinct().ToList();
        var names = teamIds.Count == 0 ? new Dictionary<Guid, string>() : (await teams.GetByIdsAsync(teamIds, cancellationToken)).ToDictionary(t => t.Id, t => t.Name);
        return TrainingMapper.ToDto(callUp, squad, dto, canEdit, viewer, now,
            meet is null ? null : season.ToDto(meet, names), matchGround is null ? null : season.ToDto(matchGround, names), injuries, suspensions, suggestedSize, isNext, seesAll);
    }

    public static string When(DateTimeOffset at) => TimeZoneInfo.ConvertTime(at, TrainingClock.Zone).ToString("dd/MM HH:mm", Spanish);

    public static DateOnly DayOf(DateTimeOffset at) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(at, TrainingClock.Zone).DateTime);

    // Los borradores solo los ve quien los prepara.
    public static Task<IReadOnlyList<MatchCallUp>> VisibleAsync(Squad squad, bool manager, ICallUpStore callUps, CancellationToken cancellationToken) =>
        manager ? callUps.GetBySquadAsync(squad.Id, cancellationToken) : callUps.GetPublishedBySquadAsync(squad.Id, cancellationToken);

    // kickoffs: la hora de cada partido, para contar a quien causó baja después de jugarlo (sin ella, solo los de ahora).
    public static IReadOnlyList<CallUpSummaryDto> Summaries(IEnumerable<MatchCallUp> list, Squad squad, Guid? viewer, IReadOnlyDictionary<Guid, DateTimeOffset>? kickoffs = null)
    {
        var players = squad.Players.ToDictionary(p => p.Id);
        return list
            .Select(c =>
            {
                var kickoff = kickoffs is not null && kickoffs.TryGetValue(c.MatchId, out var at) ? at : (DateTimeOffset?)null;
                var entries = TrainingMapper.Members(c.Entries, players, kickoff).Select(e => TrainingMapper.ToDto(e, players[e.SquadPlayerId])).ToList();
                var mine = viewer is { } me && c.IsPublished ? entries.FirstOrDefault(e => e.SquadPlayerId == me) : null;
                return new CallUpSummaryDto(c.Id, c.MatchId, c.Status, c.PublishedAt, TrainingMapper.Counts(entries), mine);
            })
            .ToList();
    }

    public static string PlayerKeyPrefix(Guid callUpId, Guid entryId) => $"callup:{callUpId}:{entryId}";

    // Donde el jugador firma sus convocatorias de partido: la pestaña «Mis convocatorias» de su agenda. Los avisos de
    // entrenamiento llevan al calendario (TrainingCalls.Link): no son convocatorias.
    public const string PlayerLink = "/mi-agenda/convocatorias";

    public static string ShortKeyPrefix(Guid callUpId) => $"callup-short:{callUpId}";

    // Enviada sin llegar al número: el cuerpo técnico y el club se enteran de cuántos faltan por convocar. Al completarla,
    // o si cambia cuántos faltan, el aviso anterior se da por resuelto (y, si sigue faltando gente, llega el nuevo).
    public static async Task SyncShortfallAsync(
        MatchCallUp callUp, Squad squad, MatchDto match, IClubStore clubs, IAlertStore alerts, TimeProvider clock, CancellationToken cancellationToken)
    {
        var missing = callUp.IsPublished ? callUp.Missing(squad) : 0;
        var prefix = ShortKeyPrefix(callUp.Id);
        var key = $"{prefix}:{missing}";
        var open = await StaffAlerts.OpenAsync(squad, clubs, alerts, prefix, clock, cancellationToken);
        var now = clock.GetUtcNow();
        foreach (var alert in open.Where(a => missing == 0 || a.Key != key))
            alert.Resolve(now);
        if (missing == 0 || callUp.Size is not { } size || open.Any(a => a.Key == key)) return;

        var more = missing == 1 ? "a 1 jugador más" : $"a {missing} jugadores más";
        await StaffAlerts.RaiseAsync(squad, clubs, alerts, AlertKind.CallUpShort, key,
            $"Faltan {missing} por convocar: {Fixture(match)}",
            $"La convocatoria del partido del {When(match.KickoffAt)} es de {size} y se ha enviado con {size - missing}. Convoca {more} para completarla.",
            $"/plantillas/{squad.Id}/partidos/{callUp.MatchId}?tab=convocatoria", DayOf(match.KickoffAt), clock, cancellationToken);
    }

    // Avisa a cada jugador con cuenta de lo que le toca: va o no va. Un aviso anterior de la misma convocatoria se da
    // por resuelto; el nuevo lleva fecha para no chocar con la clave del anterior.
    public static async Task NotifyPlayersAsync(
        MatchCallUp callUp, Squad squad, MatchDto match, string? place, IEnumerable<CallUpEntry> entries, IAlertStore alerts, TimeProvider clock, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var fixture = Fixture(match);
        var meet = callUp.MeetAt is { } at ? $" Cita: {When(at)}{(place is null ? "" : $" en {place}")}." : "";
        var list = entries.ToList();
        var players = list
            .Select(e => squad.Players.FirstOrDefault(p => p.Id == e.SquadPlayerId)?.PlayerId)
            .Where(id => id is not null).Select(id => id!.Value).Distinct().ToList();
        // Los avisos anteriores de esta convocatoria de todos los jugadores, de una vez; luego cada uno resuelve los suyos.
        var previous = await alerts.GetOpenByKeyPrefixAsync($"callup:{callUp.Id}:", players, [], null, cancellationToken);
        foreach (var entry in list)
        {
            var player = squad.Players.FirstOrDefault(p => p.Id == entry.SquadPlayerId);
            entry.MarkNotified(now);
            if (player?.PlayerId is not { } playerId) continue;

            var prefix = PlayerKeyPrefix(callUp.Id, entry.Id);
            foreach (var old in previous.Where(a => a.PlayerId == playerId && a.Key.StartsWith(prefix, StringComparison.Ordinal)))
                old.Resolve(now);

            alerts.Add(entry.Called
                ? Alert.ForPlayer(playerId, AlertKind.MatchCallUp, $"{prefix}:{now.UtcTicks}",
                    $"Vas convocado: {fixture}",
                    $"Entras en la convocatoria del partido del {When(match.KickoffAt)}.{meet} Fírmala desde la app.",
                    PlayerLink, DayOf(match.KickoffAt), now)
                : Alert.ForPlayer(playerId, AlertKind.MatchNotCalledUp, $"{prefix}:{now.UtcTicks}",
                    $"No vas convocado: {fixture}",
                    $"El cuerpo técnico ha publicado la convocatoria del partido del {When(match.KickoffAt)} y esta vez no entras. Date por enterado desde la app.",
                    PlayerLink, DayOf(match.KickoffAt), now));
        }
    }
}
