using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;

namespace Atilen.Application.Attendance;

public sealed record CloseBoxOfficeCommand(BoxOfficeKey Key, Guid? DeviceId) : ICommand<BoxOfficeDto>;

// Cerrar la taquilla deja el partido apuntado con lo contado. Puede cerrarla cualquiera que la lleve: también se cierra para
// las otras puertas.
internal sealed class CloseBoxOfficeHandler(
    BoxOfficeAccess access,
    BoxOfficeView view,
    IUnitOfWork unitOfWork,
    TimeProvider clock) : ICommandHandler<CloseBoxOfficeCommand, BoxOfficeDto>
{
    public async Task<BoxOfficeDto> Handle(CloseBoxOfficeCommand command, CancellationToken cancellationToken)
    {
        var target = await access.ResolveAsync(command.Key, cancellationToken);
        if (target.Attendance?.OpenedAt is null)
            throw new ConflictException(ErrorCode.AttendanceNotOpened);
        if (target.Attendance.IsOpen)
        {
            target.Attendance.Close(clock.GetUtcNow());
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        return await view.BuildAsync(target, command.DeviceId, cancellationToken);
    }
}
