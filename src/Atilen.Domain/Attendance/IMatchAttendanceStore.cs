namespace Atilen.Domain.Attendance;

public interface IMatchAttendanceStore
{
    // La del partido (de liga o propio) con ese identificador.
    Task<MatchAttendance?> GetAsync(Guid clubId, Guid eventId, CancellationToken cancellationToken = default);
    Task<MatchAttendance?> GetByDoorTokenAsync(string token, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<MatchAttendance>> GetByClubAsync(Guid clubId, CancellationToken cancellationToken = default);
    Task<IReadOnlyDictionary<Guid, AttendanceEntryTotals>> EntryTotalsAsync(
        IReadOnlyCollection<Guid> attendanceIds, Guid? deviceId, CancellationToken cancellationToken = default);
    Task<AttendanceEntryStamp> EntryStampAsync(Guid attendanceId, CancellationToken cancellationToken = default);
    // Cuántos móviles distintos del que pregunta han apuntado entradas desde esa hora (las otras puertas).
    Task<int> OtherDevicesSinceAsync(Guid attendanceId, Guid? deviceId, DateTimeOffset since, CancellationToken cancellationToken = default);
    // Los toques con esos identificadores, sean de la taquilla que sean (un reintento, o uno ajeno que no se toca).
    Task<IReadOnlyList<MatchAttendanceEntry>> GetEntriesAsync(IReadOnlyCollection<Guid> entryIds, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<MatchAttendanceEntry>> GetAllEntriesAsync(Guid attendanceId, CancellationToken cancellationToken = default);
    void Add(MatchAttendance attendance);
    void Remove(MatchAttendance attendance);
    void AddEntry(MatchAttendanceEntry entry);
    void RemoveEntries(IEnumerable<MatchAttendanceEntry> entries);
}
