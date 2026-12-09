namespace Atilen.Domain.Attendance;

// Lo que llevan los toques de la puerta de una taquilla (sin los deshechos): por tipo de entrada, sin entrada y, de ellos,
// los del móvil que pregunta.
public sealed record AttendanceEntryTotals(
    IReadOnlyDictionary<Guid, int> ByTicket,
    int Free,
    IReadOnlyDictionary<Guid, int> MineByTicket,
    int FreeMine,
    AttendanceEntryStamp Stamp)
{
    public static readonly AttendanceEntryTotals None =
        new(new Dictionary<Guid, int>(), 0, new Dictionary<Guid, int>(), 0, AttendanceEntryStamp.None);

    public int Of(Guid ticketId) => ByTicket.GetValueOrDefault(ticketId);

    public int MineOf(Guid ticketId) => MineByTicket.GetValueOrDefault(ticketId);
}
