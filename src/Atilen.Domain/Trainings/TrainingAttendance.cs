using Atilen.Domain.Common;

namespace Atilen.Domain.Trainings;

// Una línea de la lista: de un jugador de la plantilla (SquadPlayerId) o de uno que viene a prueba (TrialPlayerId),
// nunca de los dos.
public sealed class TrainingAttendance : Entity
{
    public Guid SessionId { get; private set; }
    public Guid? SquadPlayerId { get; private set; }
    public Guid? TrialPlayerId { get; private set; }
    public AttendanceStatus Status { get; private set; }
    public string? Reason { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    // Cuándo contestó el propio jugador desde la app (voy o no podré ir); null si no ha contestado. Lo que apunte después
    // el cuerpo técnico no lo borra: contestó.
    public DateTimeOffset? RespondedAt { get; private set; }

    public bool IsTrial => TrialPlayerId is not null;

    private TrainingAttendance() { }

    internal static TrainingAttendance Expected(Guid sessionId, Guid squadPlayerId, DateTimeOffset now) => new()
    {
        Id = NewId(),
        SessionId = sessionId,
        SquadPlayerId = Guard.NotEmpty(squadPlayerId, nameof(squadPlayerId)),
        Status = AttendanceStatus.Expected,
        UpdatedAt = now,
    };

    internal static TrainingAttendance ForTrial(Guid sessionId, Guid trialPlayerId, DateTimeOffset now) => new()
    {
        Id = NewId(),
        SessionId = sessionId,
        TrialPlayerId = Guard.NotEmpty(trialPlayerId, nameof(trialPlayerId)),
        Status = AttendanceStatus.Expected,
        UpdatedAt = now,
    };

    internal void MoveToSquadPlayer(Guid squadPlayerId)
    {
        SquadPlayerId = Guard.NotEmpty(squadPlayerId, nameof(squadPlayerId));
        TrialPlayerId = null;
    }

    internal void Set(AttendanceStatus status, string? reason, DateTimeOffset now)
    {
        Status = status;
        Reason = status == AttendanceStatus.Expected || status == AttendanceStatus.Attended || string.IsNullOrWhiteSpace(reason)
            ? null
            : Guard.NotEmpty(reason, "motivo", 200);
        UpdatedAt = now;
    }

    internal void Respond(DateTimeOffset at) => RespondedAt = at;
}
