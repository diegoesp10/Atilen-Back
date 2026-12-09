using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Squads;

namespace Atilen.Domain.Trainings;

// Una sesión de entrenamiento de una plantilla: cuándo, cuánto, de qué tipo, con qué ejercicios y quién viene. Cuando
// se crea con repetición semanal, cada sesión es una entidad propia unida a las demás por SeriesId.
public sealed class TrainingSession : AggregateRoot
{
    private readonly List<TrainingItem> _items = [];
    private readonly List<TrainingAttendance> _attendance = [];

    public Guid SquadId { get; private set; }
    public Guid? SeriesId { get; private set; }
    public TrainingKind Kind { get; private set; }
    public string Title { get; private set; } = string.Empty;
    public DateTimeOffset StartsAt { get; private set; }
    public int DurationMinutes { get; private set; }
    public string? Location { get; private set; }
    public string? Notes { get; private set; }
    public Guid? CreatedByCoachId { get; private set; }
    public Guid? CreatedByClubId { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public IReadOnlyCollection<TrainingItem> Items => _items.AsReadOnly();
    public IReadOnlyCollection<TrainingAttendance> Attendance => _attendance.AsReadOnly();

    public DateTimeOffset EndsAt => StartsAt.AddMinutes(DurationMinutes);

    public bool HasStarted(DateTimeOffset now) => StartsAt <= now;

    public bool IsDone(DateTimeOffset now) => EndsAt <= now;

    private TrainingSession() { }

    public static TrainingSession Plan(
        Squad squad, SquadEditor editor, TrainingKind kind, string? title, DateTimeOffset startsAt, int durationMinutes,
        string? location, string? notes, DateTimeOffset now, Guid? seriesId = null)
    {
        var session = new TrainingSession
        {
            Id = NewId(),
            SquadId = squad.Id,
            SeriesId = seriesId,
            CreatedByCoachId = editor.CoachId,
            CreatedByClubId = editor.ClubId,
            CreatedAt = now,
        };
        session.Apply(kind, title, startsAt, durationMinutes, location, notes, now);
        // De entrada se cuenta con toda la plantilla; el cuerpo técnico y cada jugador van diciendo quién falta.
        foreach (var player in squad.ActivePlayers)
            session._attendance.Add(TrainingAttendance.Expected(session.Id, player.Id, now));
        return session;
    }

    // Las fechas de una serie semanal: desde el primer día, los días de la semana elegidos hasta la fecha tope.
    public static IReadOnlyList<DateTimeOffset> SeriesDates(DateTimeOffset first, IReadOnlyCollection<DayOfWeek> weekdays, DateOnly until, TimeZoneInfo zone)
    {
        if (weekdays.Count == 0)
            throw new DomainException(ErrorCode.TrainingRepeatWeekdays);

        var dates = new List<DateTimeOffset>();
        var local = TimeZoneInfo.ConvertTime(first, zone);
        var time = local.TimeOfDay;
        for (var day = DateOnly.FromDateTime(local.DateTime); day <= until; day = day.AddDays(1))
        {
            if (!weekdays.Contains(day.DayOfWeek)) continue;
            var localDate = day.ToDateTime(TimeOnly.FromTimeSpan(time), DateTimeKind.Unspecified);
            dates.Add(new DateTimeOffset(localDate, zone.GetUtcOffset(localDate)));
            if (dates.Count > TrainingCatalog.MaxSeriesSessions)
                throw new DomainException(ErrorCode.TrainingRepeatRange, TrainingCatalog.MaxSeriesSessions);
        }
        return dates;
    }

    // Un entrenamiento que ya ha acabado es historia: no cambia ni el día, ni la duración, ni los ejercicios. Lo único que
    // se sigue tocando es la lista (quién vino y quién faltó), y se puede anular si se creó por error.
    public void EnsureEditable(DateTimeOffset now)
    {
        if (IsDone(now))
            throw new DomainException(ErrorCode.TrainingPastLocked);
    }

    // Con ejercicios, la sesión dura lo que suman (el cuerpo técnico no la escribe aparte).
    public void Update(TrainingKind kind, string? title, DateTimeOffset startsAt, int durationMinutes, string? location, string? notes, DateTimeOffset now)
    {
        EnsureEditable(now);
        Apply(kind, title, startsAt, _items.Count > 0 ? PlannedMinutes : durationMinutes, location, notes, now);
    }

    private void Apply(TrainingKind kind, string? title, DateTimeOffset startsAt, int durationMinutes, string? location, string? notes, DateTimeOffset now)
    {
        var details = SessionDetails.Checked(kind, title, startsAt, durationMinutes, location, notes);
        Kind = details.Kind;
        Title = details.Title;
        StartsAt = details.StartsAt;
        DurationMinutes = details.DurationMinutes;
        Location = details.Location;
        Notes = details.Notes;
        UpdatedAt = now;
    }

    // Los ejercicios de la sesión se guardan enteros, en el orden que llegan.
    public void ReplaceItems(IReadOnlyList<TrainingItemDraft> drafts, DateTimeOffset now)
    {
        EnsureEditable(now);
        var checkedItems = TrainingItemRules.Checked(drafts, out var planned);
        var items = checkedItems.Select((draft, order) => TrainingItem.Create(Id, order, draft)).ToList();

        _items.Clear();
        _items.AddRange(items);
        if (planned is { } minutes) DurationMinutes = minutes;
        UpdatedAt = now;
    }

    public int PlannedMinutes => _items.Sum(i => i.DurationMinutes);

    // Alta nueva en la plantilla después de preparar la sesión: se le cuenta como esperado, pero solo si ya era de la
    // plantilla cuando empezó (un fichaje de marzo no estaba citado a un entrenamiento de octubre).
    public void EnsureAttendanceFor(IEnumerable<SquadPlayer> players, DateTimeOffset now)
    {
        foreach (var player in players)
        {
            if (!player.IsActive || !WasInSquad(player) || _attendance.Any(a => a.SquadPlayerId == player.Id)) continue;
            _attendance.Add(TrainingAttendance.Expected(Id, player.Id, now));
        }
    }

    // Quien era de la plantilla a la hora de la sesión: dado de alta antes y sin baja hasta después.
    public bool WasInSquad(SquadPlayer player) => WasInSquadAt(player, StartsAt);

    public static bool WasInSquadAt(SquadPlayer player, DateTimeOffset at) =>
        player.AddedAt <= at && (player.LeftAt is null || player.LeftAt > at);

    // Lo que fue, una vez acabada la sesión: quien contaba con venir vino y quien avisó de que faltaba faltó. Antes de que
    // acabe, lo que hay anotado tal cual. El cuerpo técnico corrige después lo que no fuera así.
    public static AttendanceStatus Settled(AttendanceStatus status, bool done) =>
        !done ? status : status switch
        {
            AttendanceStatus.Expected => AttendanceStatus.Attended,
            AttendanceStatus.WillMiss => AttendanceStatus.Missed,
            _ => status,
        };

    public TrainingAttendance SetAttendance(Guid squadPlayerId, AttendanceStatus status, string? reason, DateTimeOffset now)
    {
        var entry = _attendance.FirstOrDefault(a => a.SquadPlayerId == squadPlayerId)
            ?? throw new DomainException(ErrorCode.SquadPlayerNotMember);
        return Set(entry, status, reason, now);
    }

    public TrainingAttendance SetTrialAttendance(Guid trialPlayerId, AttendanceStatus status, string? reason, DateTimeOffset now)
    {
        var entry = _attendance.FirstOrDefault(a => a.TrialPlayerId == trialPlayerId)
            ?? throw new DomainException(ErrorCode.TrialPlayerNotInSession);
        return Set(entry, status, reason, now);
    }

    private TrainingAttendance Set(TrainingAttendance entry, AttendanceStatus status, string? reason, DateTimeOffset now)
    {
        if (!Enum.IsDefined(status))
            throw new DomainException(ErrorCode.TrainingAttendanceInvalid);
        if (IsDone(now))
        {
            if (status is AttendanceStatus.Expected or AttendanceStatus.WillMiss)
                throw new DomainException(ErrorCode.TrainingAttendanceSettled);
            // Confirmar lo que ya se daba por hecho no borra lo anotado: el «faltó» de quien avisó sigue diciendo que avisó.
            if (Settled(entry.Status, true) == status) status = entry.Status;
        }

        entry.Set(status, reason, now);
        UpdatedAt = now;
        return entry;
    }

    // El jugador contesta él mismo antes de que empiece la sesión: que va (o que al final sí) o que no podrá ir. Queda
    // cuándo contestó, para contar quién ha contestado y quién ha confirmado que va.
    public TrainingAttendance ReportOwnAbsence(Guid squadPlayerId, bool willMiss, string? reason, DateTimeOffset now)
    {
        if (HasStarted(now))
            throw new DomainException(ErrorCode.TrainingAbsencePast);

        var entry = SetAttendance(squadPlayerId, willMiss ? AttendanceStatus.WillMiss : AttendanceStatus.Expected, reason, now);
        entry.Respond(now);
        return entry;
    }

    public TrainingAttendance? AttendanceOf(Guid squadPlayerId) => _attendance.FirstOrDefault(a => a.SquadPlayerId == squadPlayerId);

    public TrainingAttendance? TrialAttendanceOf(Guid trialPlayerId) => _attendance.FirstOrDefault(a => a.TrialPlayerId == trialPlayerId);

    // Un jugador de prueba viene a esta sesión: se le pasa lista como a los demás (si ya estaba, no cambia nada).
    public TrainingAttendance AddTrialPlayer(TrialPlayer trialPlayer, DateTimeOffset now)
    {
        if (trialPlayer.SquadId != SquadId)
            throw new DomainException(ErrorCode.TrialPlayerNotFound, trialPlayer.Id);
        if (trialPlayer.IsPromoted)
            throw new DomainException(ErrorCode.TrialPlayerPromoted, trialPlayer.FullName);

        if (TrialAttendanceOf(trialPlayer.Id) is { } existing) return existing;
        var entry = TrainingAttendance.ForTrial(Id, trialPlayer.Id, now);
        _attendance.Add(entry);
        UpdatedAt = now;
        return entry;
    }

    public void RemoveTrialPlayer(Guid trialPlayerId, DateTimeOffset now)
    {
        var entry = TrialAttendanceOf(trialPlayerId)
            ?? throw new DomainException(ErrorCode.TrialPlayerNotInSession);
        _attendance.Remove(entry);
        UpdatedAt = now;
    }

    // Dos fichas de la misma persona que se juntan: su línea pasa a la que se queda. Si las dos tenían, se queda la de la
    // que se queda con lo anotado de la otra cuando la suya solo decía que se le esperaba.
    public void MergeAttendance(Guid fromSquadPlayerId, Guid toSquadPlayerId, DateTimeOffset now)
    {
        var from = AttendanceOf(fromSquadPlayerId);
        if (from is null) return;

        var to = AttendanceOf(toSquadPlayerId);
        if (to is null)
        {
            from.MoveToSquadPlayer(toSquadPlayerId);
        }
        else
        {
            var replaced = to.Status == AttendanceStatus.Expected && from.Status != AttendanceStatus.Expected;
            if (replaced) to.Set(from.Status, from.Reason, now);
            if (from.RespondedAt is { } answered && (replaced || to.RespondedAt is null)) to.Respond(answered);
            _attendance.Remove(from);
        }

        UpdatedAt = now;
    }

    // Al jugador de prueba le han hecho ficha: su línea pasa a ser la del jugador de la plantilla, con lo que ya se
    // había anotado de él. Si por lo que sea ya tenía línea como jugador, se queda la de la ficha y se quita la de prueba.
    public void PromoteTrialPlayer(Guid trialPlayerId, Guid squadPlayerId, DateTimeOffset now)
    {
        var entry = TrialAttendanceOf(trialPlayerId);
        if (entry is null) return;

        if (AttendanceOf(squadPlayerId) is not null)
            _attendance.Remove(entry);
        else
            entry.MoveToSquadPlayer(squadPlayerId);
        UpdatedAt = now;
    }
}
