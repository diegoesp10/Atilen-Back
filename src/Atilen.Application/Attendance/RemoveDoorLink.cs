using Atilen.Application.Abstractions.Messaging;
using Atilen.Domain.Common;

namespace Atilen.Application.Attendance;

public sealed record RemoveDoorLinkCommand(Guid MatchId) : ICommand<BoxOfficeDto>;

internal sealed class RemoveDoorLinkHandler(
    BoxOfficeAccess access,
    BoxOfficeView view,
    IUnitOfWork unitOfWork,
    TimeProvider clock) : ICommandHandler<RemoveDoorLinkCommand, BoxOfficeDto>
{
    public async Task<BoxOfficeDto> Handle(RemoveDoorLinkCommand command, CancellationToken cancellationToken)
    {
        var target = await access.ResolveAsync(new BoxOfficeKey.OfClub(command.MatchId), cancellationToken);
        if (target.Attendance?.DoorToken is not null)
        {
            target.Attendance.RemoveDoorToken(clock.GetUtcNow());
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        return await view.BuildAsync(target, null, cancellationToken);
    }
}
