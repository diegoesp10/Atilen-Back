using Atilen.Application.Matches;
using Atilen.Application.Squads.Injuries;
using Atilen.Application.Squads.Suspensions;
using Atilen.Domain.Squads;
using Atilen.Domain.Trainings;

namespace Atilen.Application.Trainings;

internal static class TrainingMapper
{
    public static TrainingCatalogDto Catalog() => new(
        TrainingCatalog.Kinds.Select(k => new TrainingKindDto(k.Kind, k.Label, k.Description)).ToList(),
        TrainingCatalog.ExerciseTypes.Select(t => new ExerciseTypeDto(t.Type, t.Label, t.Description)).ToList(),
        TrainingCatalog.MinDurationMinutes,
        TrainingCatalog.MaxDurationMinutes,
        TrainingCatalog.MaxItems,
        TrainingCatalog.MaxSeriesSessions);

    public static ExerciseDto ToDto(Exercise exercise) =>
        new(exercise.Id, exercise.Name, exercise.Type, TrainingCatalog.Info(exercise.Type).Label, exercise.DurationMinutes, exercise.Description, exercise.Material, exercise.UpdatedAt);

    public static IReadOnlyList<ExerciseDto> ToList(IEnumerable<Exercise> exercises) =>
        exercises.OrderBy(e => e.Type).ThenBy(e => e.Name).Select(ToDto).ToList();

    public static TrainingItemDto ToDto(TrainingItem item) =>
        new(item.Id, item.Order, item.ExerciseId, item.Name, item.Type, TrainingCatalog.Info(item.Type).Label, item.DurationMinutes, item.Notes, TrainingGroups.Positions(item.Groups));

    public static TrainingAttendanceDto ToDto(TrainingAttendance attendance, SquadPlayer? player, bool done) =>
        new(attendance.SquadPlayerId, null, player?.FullName ?? "Jugador", player?.ShirtNumber, player?.IsLinked ?? false, false,
            TrainingSession.Settled(attendance.Status, done), attendance.Reason, attendance.UpdatedAt, done && attendance.Status == AttendanceStatus.WillMiss,
            Left: player is { IsActive: false }, RespondedAt: attendance.RespondedAt);

    public static TrainingAttendanceDto ToDto(TrainingAttendance attendance, TrialPlayer? trial, bool done) =>
        new(null, attendance.TrialPlayerId, trial?.FullName ?? "Jugador a prueba", null, false, true,
            TrainingSession.Settled(attendance.Status, done), attendance.Reason, attendance.UpdatedAt, done && attendance.Status == AttendanceStatus.WillMiss);

    public static TrialPlayerDto ToDto(TrialPlayer trial, TrialAttendanceCounts? counts) =>
        new(trial.Id, trial.FullName, trial.Notes, trial.CreatedAt, counts?.Sessions ?? 0, counts?.Attended ?? 0, trial.PromotedSquadPlayerId, trial.PromotedAt);

    // Las líneas que cuentan: las de quien era de la plantilla a la hora de la sesión (el que aún no tiene línea cuenta como
    // esperado; quien tenía línea y causó baja después sigue contando en esa) y las de prueba apuntadas a la sesión. Las
    // de quien ya se había ido (sesiones planificadas antes de su baja) no salen: ya no le tocan.
    private static IEnumerable<(TrainingAttendance? Line, SquadPlayer? Player, Guid? TrialPlayerId)> Rows(TrainingSession session, Squad squad)
    {
        foreach (var player in squad.Players)
        {
            var line = session.AttendanceOf(player.Id);
            if (player.IsActive ? line is not null || session.WasInSquad(player) : line is not null && session.WasInSquad(player))
                yield return (line, player, null);
        }
        foreach (var line in session.Attendance.Where(a => a.IsTrial))
            yield return (line, null, line.TrialPlayerId);
    }

    public static DateOnly DayOf(TrainingSession session) => CallUps.DayOf(session.StartsAt);

    // El que estaba lesionado ese día no entrena: su línea dice por qué y no cuenta como esperado, vino ni faltó. El que se
    // lesionó en esta misma sesión sí estaba: su línea sigue como la pasaron y dice que se lesionó aquí.
    public static TrainingAttendanceDto WithInjury(TrainingAttendanceDto line, TrainingSession session, InjuryView injuries)
    {
        if (line.SquadPlayerId is not { } id) return line;
        if (injuries.On(id, DayOf(session), session.Id) is { } injury)
            return line with { Injured = true, Injury = injuries.BriefFor(id, injury), Status = AttendanceStatus.Expected, Reason = null, Warned = false, RespondedAt = null };
        return injuries.BriefFor(id, injuries.At(id, session.Id)) is { } here ? line with { InjuredHere = true, HereInjury = here } : line;
    }

    // El resumen que ve cualquiera de la plantilla: cuántos, sin decir quiénes.
    public static AttendanceCountsDto Counts(TrainingSession session, Squad squad, DateTimeOffset now, InjuryView? injuries = null)
    {
        var done = session.IsDone(now);
        var day = DayOf(session);
        var rows = Rows(session, squad)
            .Select(r => (
                Trial: r.Player is null,
                Injured: r.Player is { } p && injuries?.On(p.Id, day, session.Id) is not null,
                Status: TrainingSession.Settled(r.Line?.Status ?? AttendanceStatus.Expected, done),
                Answered: r.Line?.RespondedAt is not null))
            .ToList();
        var statuses = rows.Where(r => !r.Injured).Select(r => r.Status).ToList();
        var squadRows = rows.Where(r => !r.Trial).ToList();
        var answered = squadRows.Where(r => !r.Injured && r.Answered).ToList();
        static bool Coming(AttendanceStatus status) => status is AttendanceStatus.Expected or AttendanceStatus.Attended;
        return new AttendanceCountsDto(
            statuses.Count(s => s == AttendanceStatus.Expected),
            statuses.Count(s => s == AttendanceStatus.WillMiss),
            statuses.Count(s => s == AttendanceStatus.Attended),
            statuses.Count(s => s == AttendanceStatus.Missed),
            rows.Count(r => r.Injured),
            squadRows.Count,
            answered.Count,
            answered.Count(r => Coming(r.Status)),
            rows.Count(r => r.Trial && Coming(r.Status)));
    }

    public static TrainingSessionDto ToDto(
        TrainingSession session, Squad squad, IReadOnlyDictionary<Guid, TrialPlayer> trials, bool canEdit, Guid? viewerSquadPlayerId, DateTimeOffset now,
        InjuryView? injuries = null, bool seesAll = false)
    {
        injuries ??= InjuryView.None;
        var done = session.IsDone(now);
        var supervises = canEdit || seesAll;
        var attendance = Rows(session, squad)
            // Un jugador ve solo su línea: quién va, quién falta y por qué es del cuerpo técnico y del club. De los
            // compañeros tiene el resumen (Counts), sin nombres.
            .Where(r => supervises || r.Player is { } player && player.Id == viewerSquadPlayerId)
            .Select(r => r.Player is { } player
                ? WithInjury(r.Line is { } line
                    ? ToDto(line, player, done)
                    : new TrainingAttendanceDto(player.Id, null, player.FullName, player.ShirtNumber, player.IsLinked, false,
                        TrainingSession.Settled(AttendanceStatus.Expected, done), null, session.CreatedAt), session, injuries)
                : ToDto(r.Line!, trials.GetValueOrDefault(r.TrialPlayerId!.Value), done))
            .OrderBy(a => a.Trial)
            .ThenBy(a => a.PlayerName)
            .ToList();
        var mine = viewerSquadPlayerId is { } me ? attendance.FirstOrDefault(a => a.SquadPlayerId == me) : null;

        return new TrainingSessionDto(
            session.Id, session.SquadId, session.SeriesId, session.Kind, TrainingCatalog.Info(session.Kind).Label, session.Title,
            session.StartsAt, session.EndsAt, session.DurationMinutes, session.Location, session.Notes, session.PlannedMinutes,
            session.HasStarted(now), done,
            session.Items.OrderBy(i => i.Order).Select(ToDto).ToList(),
            attendance, Counts(session, squad, now, injuries), canEdit, mine, supervises);
    }

    public static TrainingSummaryDto ToSummary(TrainingSession session, Squad squad, Guid? viewerSquadPlayerId, DateTimeOffset now, InjuryView? injuries = null)
    {
        injuries ??= InjuryView.None;
        var done = session.IsDone(now);
        var mine = viewerSquadPlayerId is { } me && session.AttendanceOf(me) is { } own
            ? WithInjury(ToDto(own, squad.Players.FirstOrDefault(p => p.Id == me), done), session, injuries)
            : null;
        return new TrainingSummaryDto(
            session.Id, session.SquadId, session.SeriesId, session.Kind, TrainingCatalog.Info(session.Kind).Label, session.Title,
            session.StartsAt, session.EndsAt, session.DurationMinutes, session.Location, session.Items.Count, session.PlannedMinutes,
            session.HasStarted(now), done, Counts(session, squad, now, injuries), mine);
    }

    public static CallUpEntryDto ToDto(CallUpEntry entry, SquadPlayer? player) =>
        new(entry.Id, entry.SquadPlayerId, player?.FullName ?? "Jugador", player?.ShirtNumber, player?.IsLinked ?? false, entry.Called, entry.Response, entry.RespondedAt,
            player?.IsLinked == true ? entry.NotifiedAt : null, entry.SeenAt, Left: player is { IsActive: false });

    // Las líneas de una convocatoria que cuentan: las de quien seguía en la plantilla a la hora del partido (quien causó
    // baja después sale como historial; quien se fue antes, ya no).
    public static IEnumerable<CallUpEntry> Members(IEnumerable<CallUpEntry> entries, IReadOnlyDictionary<Guid, SquadPlayer> players, DateTimeOffset? kickoffAt) =>
        entries.Where(e => players.TryGetValue(e.SquadPlayerId, out var p) && (p.IsActive || kickoffAt is { } at && p.WasMemberAt(at)));

    public static CallUpCountsDto Counts(IReadOnlyList<CallUpEntryDto> entries) =>
        new(entries.Count(e => e.Called),
            entries.Count(e => e.Called && e.Response == CallUpResponse.Confirmed),
            entries.Count(e => e.Called && e.Response == CallUpResponse.Pending),
            entries.Count(e => !e.Called && e.Response == CallUpResponse.Acknowledged),
            entries.Count(e => e.SentAt is not null),
            entries.Count(e => e.SeenAt is not null));

    // Sin contar la que se hizo en ese mismo partido: hasta lesionarse, jugó.
    public static CallUpEntryDto WithInjury(CallUpEntryDto entry, DateTimeOffset kickoffAt, Guid matchId, InjuryView injuries) =>
        injuries.On(entry.SquadPlayerId, CallUps.DayOf(kickoffAt), matchId) is { } injury
            ? entry with { Injured = true, Injury = injuries.BriefFor(entry.SquadPlayerId, injury) }
            : entry;

    // Los sancionados son públicos para la plantilla (los publica la federación); las amarillas que lleva, también.
    public static CallUpEntryDto WithSuspension(CallUpEntryDto entry, Guid matchId, SuspensionCalendar suspensions) =>
        suspensions.On(entry.SquadPlayerId, matchId) is { } suspension
            ? entry with { Suspended = true, Suspension = SuspensionReader.Brief(suspension) }
            : entry with { CycleYellows = suspensions.YellowsBefore(entry.SquadPlayerId, matchId) };

    public static MatchCallUpDto ToDto(
        MatchCallUp? callUp, Squad squad, MatchDto match, bool canEdit, Guid? viewerSquadPlayerId, DateTimeOffset now,
        Atilen.Application.Grounds.GroundDto? meetGround = null, Atilen.Application.Grounds.GroundDto? matchGround = null,
        InjuryView? injuries = null, SuspensionCalendar? suspensions = null, int? suggestedSize = null, bool isNext = false, bool seesAll = false)
    {
        injuries ??= InjuryView.None;
        suspensions ??= SuspensionCalendar.Empty;
        var players = squad.Players.ToDictionary(p => p.Id);
        var entries = callUp is null
            ? squad.ActivePlayers.Select(p => new CallUpEntryDto(Guid.Empty, p.Id, p.FullName, p.ShirtNumber, p.IsLinked, false, CallUpResponse.Pending, null, null, null)).ToList()
            : Members(callUp.Entries, players, match.KickoffAt).Select(e => ToDto(e, players[e.SquadPlayerId])).ToList();
        entries = entries
            .Select(e => WithSuspension(WithInjury(e, match.KickoffAt, match.Id, injuries), match.Id, suspensions))
            .OrderByDescending(e => e.Called).ThenBy(e => e.PlayerName).ToList();
        var mine = viewerSquadPlayerId is { } me ? entries.FirstOrDefault(e => e.SquadPlayerId == me) : null;

        return new MatchCallUpDto(
            callUp?.Id, squad.Id, match, callUp?.Status ?? CallUpStatus.Draft, callUp?.MeetAt, meetGround, callUp?.MeetPlace, callUp?.Notes,
            callUp?.PublishedAt, match.KickoffAt <= now, entries, Counts(entries), canEdit, mine, matchGround,
            squad.CallUpSize ?? callUp?.Size, squad.CallUpSize is not null, canEdit ? suggestedSize : null, CallUpStamp.Of(callUp, match.KickoffAt <= now), isNext,
            canEdit || seesAll);
    }
}
