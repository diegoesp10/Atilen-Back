using Atilen.Domain.Attendance;

namespace Atilen.Application.Tests.Attendance;

internal sealed class MemoryAttendances : IMatchAttendanceStore
{
    public List<MatchAttendance> Items { get; } = [];
    public List<MatchAttendanceEntry> Entries { get; } = [];

    public Task<MatchAttendance?> GetAsync(Guid clubId, Guid matchId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Items.FirstOrDefault(a => a.ClubId == clubId && a.EventId == matchId));

    public Task<MatchAttendance?> GetByDoorTokenAsync(string token, CancellationToken cancellationToken = default) =>
        Task.FromResult(Items.FirstOrDefault(a => a.DoorToken == token));

    public Task<IReadOnlyList<MatchAttendance>> GetByClubAsync(Guid clubId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<MatchAttendance>>(Items.Where(a => a.ClubId == clubId).ToList());

    public Task<IReadOnlyDictionary<Guid, AttendanceEntryTotals>> EntryTotalsAsync(
        IReadOnlyCollection<Guid> attendanceIds, Guid? deviceId, CancellationToken cancellationToken = default)
    {
        var result = new Dictionary<Guid, AttendanceEntryTotals>();
        foreach (var id in attendanceIds)
        {
            var all = Entries.Where(e => e.AttendanceId == id).ToList();
            if (all.Count == 0) continue;
            var live = all.Where(e => e.UndoneAt is null).ToList();
            var mine = live.Where(e => e.DeviceId == deviceId).ToList();
            result[id] = new AttendanceEntryTotals(
                ByTicket(live), live.Count(e => e.TicketId is null), ByTicket(mine), mine.Count(e => e.TicketId is null), AttendanceEntryStamp.Of(all));
        }
        return Task.FromResult<IReadOnlyDictionary<Guid, AttendanceEntryTotals>>(result);
    }

    private static Dictionary<Guid, int> ByTicket(IEnumerable<MatchAttendanceEntry> entries) =>
        entries.Where(e => e.TicketId is not null).GroupBy(e => e.TicketId!.Value).ToDictionary(g => g.Key, g => g.Count());

    public Task<AttendanceEntryStamp> EntryStampAsync(Guid attendanceId, CancellationToken cancellationToken = default) =>
        Task.FromResult(AttendanceEntryStamp.Of(Entries.Where(e => e.AttendanceId == attendanceId).ToList()));

    public Task<int> OtherDevicesSinceAsync(Guid attendanceId, Guid? deviceId, DateTimeOffset since, CancellationToken cancellationToken = default) =>
        Task.FromResult(Entries.Where(e => e.AttendanceId == attendanceId && e.RecordedAt >= since && e.DeviceId != deviceId).Select(e => e.DeviceId).Distinct().Count());

    public Task<IReadOnlyList<MatchAttendanceEntry>> GetEntriesAsync(IReadOnlyCollection<Guid> entryIds, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<MatchAttendanceEntry>>(Entries.Where(e => entryIds.Contains(e.Id)).ToList());

    public Task<IReadOnlyList<MatchAttendanceEntry>> GetAllEntriesAsync(Guid attendanceId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<MatchAttendanceEntry>>(Entries.Where(e => e.AttendanceId == attendanceId).ToList());

    public void Add(MatchAttendance attendance) => Items.Add(attendance);

    public void Remove(MatchAttendance attendance)
    {
        Items.Remove(attendance);
        Entries.RemoveAll(e => e.AttendanceId == attendance.Id);
    }

    public void AddEntry(MatchAttendanceEntry entry) => Entries.Add(entry);

    public void RemoveEntries(IEnumerable<MatchAttendanceEntry> entries)
    {
        foreach (var entry in entries.ToList()) Entries.Remove(entry);
    }
}
