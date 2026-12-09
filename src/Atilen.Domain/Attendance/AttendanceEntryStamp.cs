namespace Atilen.Domain.Attendance;

// Lo que cambia con cada toque o cada «Deshacer» de cualquier móvil (también los deshechos): para la huella de la taquilla.
public sealed record AttendanceEntryStamp(int Recorded, int Undone, DateTimeOffset? LastRecordedAt, DateTimeOffset? LastUndoneAt)
{
    public static readonly AttendanceEntryStamp None = new(0, 0, null, null);

    public static AttendanceEntryStamp Of(IReadOnlyCollection<MatchAttendanceEntry> entries) =>
        entries.Count == 0
            ? None
            : new(entries.Count, entries.Count(e => e.UndoneAt is not null), entries.Max(e => e.RecordedAt), entries.Max(e => e.UndoneAt));
}
