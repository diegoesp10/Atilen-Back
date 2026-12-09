using Atilen.Application.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Follows;

namespace Atilen.Application.Personal;

internal static class Follows
{
    public static async Task<Follow> MineAsync(IFollowStore follows, FollowOwner owner, Guid followId, CancellationToken cancellationToken)
    {
        var follow = await follows.GetByIdAsync(followId, cancellationToken);
        return follow is not null && follow.IsOwnedBy(owner)
            ? follow
            : throw new NotFoundException(ErrorCode.FollowNotFound, followId);
    }
}
