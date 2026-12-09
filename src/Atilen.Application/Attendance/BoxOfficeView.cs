using Atilen.Domain.Attendance;
using Atilen.Domain.Teams;

namespace Atilen.Application.Attendance;

internal sealed class BoxOfficeView(IMatchAttendanceStore attendances, ITeamStore teams, TimeProvider clock)
{
    // Las otras puertas: los móviles que han apuntado entradas en el último cuarto de hora.
    private static readonly TimeSpan RecentDevices = TimeSpan.FromMinutes(15);

    public async Task<BoxOfficeDto> BuildAsync(BoxOfficeTarget target, Guid? deviceId, CancellationToken cancellationToken)
    {
        var (match, attendance) = (target.Match, target.Attendance);
        var now = clock.GetUtcNow();
        var entries = attendance is null
            ? AttendanceEntryTotals.None
            : (await attendances.EntryTotalsAsync([attendance.Id], deviceId, cancellationToken)).GetValueOrDefault(attendance.Id, AttendanceEntryTotals.None);
        var others = attendance is { IsOpen: true }
            ? await attendances.OtherDevicesSinceAsync(attendance.Id, deviceId, now - RecentDevices, cancellationToken)
            : 0;
        var teamMap = await ClubAttendance.TeamsOfAsync([match], teams, cancellationToken);

        var tickets = (attendance?.Tickets ?? [])
            .OrderBy(t => t.Order)
            .Select(t =>
            {
                var count = t.Sold + entries.Of(t.Id);
                return new BoxOfficeTicketDto(t.Id, t.Name, t.PriceCents, count, (long)t.PriceCents * count, entries.MineOf(t.Id));
            })
            .ToList();
        var free = (attendance?.FreeEntries ?? 0) + entries.Free;
        var status = attendance?.OpenedAt is null ? BoxOfficeStatus.NotOpened : attendance.IsOpen ? BoxOfficeStatus.Open : BoxOfficeStatus.Closed;
        var opens = MatchAttendance.OpensFor(match.KickoffAt, match.Status, now);
        var canOpen = target.ByDoor ? opens && status == BoxOfficeStatus.NotOpened : opens && status != BoxOfficeStatus.Open;

        return new BoxOfficeDto(
            match.Id,
            teamMap.GetValueOrDefault(target.TeamId)?.Name ?? string.Empty,
            match.ToDto(teamMap),
            ClubAttendance.Currency,
            status,
            canOpen,
            target.ByDoor,
            attendance?.OpenedAt,
            attendance?.ClosedAt,
            tickets,
            free,
            entries.FreeMine,
            free + tickets.Sum(t => t.Count),
            tickets.Sum(t => t.AmountCents),
            entries.FreeMine + tickets.Sum(t => t.Mine),
            tickets.Sum(t => (long)t.PriceCents * t.Mine),
            others,
            ClubAttendance.StampOf(attendance, entries.Stamp),
            target.ByDoor ? null : attendance?.DoorToken,
            attendance?.DoorToken is null ? null : MatchAttendance.DoorLinkLastDay(match.KickoffAt),
            match.OwnDto);
    }
}
