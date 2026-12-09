using Atilen.Domain.Common;

namespace Atilen.Domain.Attendance;

// Una persona que entra por la puerta con la taquilla en directo: con un tipo de entrada (TicketId) o sin entrada (null).
// El identificador lo pone el móvil que la apunta, así un reintento no la cuenta dos veces. Deshacerla la deja marcada
// (UndoneAt) en vez de borrarla, para que los otros móviles noten el cambio.
public sealed class MatchAttendanceEntry : Entity
{
    public Guid AttendanceId { get; private set; }
    public Guid? TicketId { get; private set; }
    public Guid DeviceId { get; private set; }
    // La hora del móvil al tocar; RecordedAt, la del servidor al recibirlo.
    public DateTimeOffset MadeAt { get; private set; }
    public DateTimeOffset RecordedAt { get; private set; }
    public DateTimeOffset? UndoneAt { get; private set; }

    private MatchAttendanceEntry() { }

    internal static MatchAttendanceEntry Create(Guid id, Guid attendanceId, Guid? ticketId, Guid deviceId, DateTimeOffset madeAt, DateTimeOffset now) =>
        new()
        {
            Id = Guard.NotEmpty(id, "toque"),
            AttendanceId = attendanceId,
            TicketId = ticketId,
            DeviceId = Guard.NotEmpty(deviceId, "móvil"),
            MadeAt = madeAt,
            RecordedAt = now,
        };

    internal void Undo(DateTimeOffset now) => UndoneAt ??= now;
}
