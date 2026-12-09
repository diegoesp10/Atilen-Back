using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Domain.Attendance;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Matches;

namespace Atilen.Application.Attendance;

public sealed record CreateDoorLinkCommand(Guid MatchId) : ICommand<BoxOfficeDto>;

// El enlace de la puerta: lo saca la cuenta del club (uno nuevo deja sin valor el anterior) para quien vaya a cobrar, que
// no necesita cuenta. Vale hasta el día siguiente al del partido.
internal sealed class CreateDoorLinkHandler(
    BoxOfficeAccess access,
    BoxOfficeView view,
    IMatchAttendanceStore attendances,
    IUnitOfWork unitOfWork,
    TimeProvider clock) : ICommandHandler<CreateDoorLinkCommand, BoxOfficeDto>
{
    public async Task<BoxOfficeDto> Handle(CreateDoorLinkCommand command, CancellationToken cancellationToken)
    {
        var target = await access.ResolveAsync(new BoxOfficeKey.OfClub(command.MatchId), cancellationToken);
        var now = clock.GetUtcNow();
        if (target.Match.Status == MatchStatus.Cancelled || SpainTime.Today(now) > MatchAttendance.DoorLinkLastDay(target.Match.KickoffAt))
            throw new ConflictException(ErrorCode.AttendanceNotMatchDay);

        var attendance = target.Attendance;
        if (attendance is null)
        {
            attendance = target.Match.NewAttendance(target.Club.Id, target.TeamId, now);
            attendances.Add(attendance);
        }
        attendance.NewDoorToken(now);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return await view.BuildAsync(target with { Attendance = attendance }, null, cancellationToken);
    }
}
