using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Domain.Alerts;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Passes;

namespace Atilen.Application.Passes;

public sealed record CancelPassRequestCommand(Guid RequestId) : ICommand<bool>;

internal sealed class CancelPassRequestHandler(
    ICurrentUser currentUser,
    IMatchPassRequestStore requests,
    IAlertStore alerts,
    IUnitOfWork unitOfWork,
    TimeProvider clock) : ICommandHandler<CancelPassRequestCommand, bool>
{
    public async Task<bool> Handle(CancelPassRequestCommand command, CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not { } userId) throw new UnauthenticatedException();

        var request = await requests.GetByIdAsync(command.RequestId, cancellationToken);
        if (request is null || request.RequesterUserId != userId)
            throw new NotFoundException(ErrorCode.PassRequestNotFound, command.RequestId);

        var now = clock.GetUtcNow();
        request.Cancel(now);
        await PassRequestAlerts.ResolveAsync(request, alerts, now, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return true;
    }
}
