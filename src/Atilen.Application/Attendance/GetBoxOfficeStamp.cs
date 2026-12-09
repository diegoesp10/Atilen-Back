using Atilen.Application.Abstractions.Messaging;
using Atilen.Domain.Attendance;

namespace Atilen.Application.Attendance;

public sealed record GetBoxOfficeStampQuery(BoxOfficeKey Key) : IQuery<BoxOfficeStampDto>;

// La huella sola, para que los móviles de la puerta y la página del club pregunten a menudo sin pedirlo todo.
internal sealed class GetBoxOfficeStampHandler(BoxOfficeAccess access, IMatchAttendanceStore attendances)
    : IQueryHandler<GetBoxOfficeStampQuery, BoxOfficeStampDto>
{
    public async Task<BoxOfficeStampDto> Handle(GetBoxOfficeStampQuery query, CancellationToken cancellationToken)
    {
        var attendance = (await access.ResolveAsync(query.Key, cancellationToken)).Attendance;
        var entries = attendance is null ? AttendanceEntryStamp.None : await attendances.EntryStampAsync(attendance.Id, cancellationToken);
        return new BoxOfficeStampDto(ClubAttendance.StampOf(attendance, entries));
    }
}
