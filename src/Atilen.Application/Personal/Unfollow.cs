using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Licensing;
using Atilen.Domain.Common;
using Atilen.Domain.Follows;

namespace Atilen.Application.Personal;

public sealed record UnfollowCommand(Guid FollowId) : ICommand<bool>;

internal sealed class UnfollowHandler(ICurrentUser currentUser, ILicenseGate gate, IFollowStore follows, IUnitOfWork unitOfWork)
    : ICommandHandler<UnfollowCommand, bool>
{
    public async Task<bool> Handle(UnfollowCommand command, CancellationToken cancellationToken)
    {
        var owner = await PersonalAccess.FollowerAsync(currentUser, gate, cancellationToken);
        var follow = await Follows.MineAsync(follows, owner, command.FollowId, cancellationToken);
        follows.Remove(follow);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return true;
    }
}
