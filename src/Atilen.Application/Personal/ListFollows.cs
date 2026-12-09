using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Licensing;
using Atilen.Domain.Follows;

namespace Atilen.Application.Personal;

public sealed record ListFollowsQuery : IQuery<IReadOnlyList<FollowDto>>;

internal sealed class ListFollowsHandler(ICurrentUser currentUser, ILicenseGate gate, IFollowStore follows, FollowCards cards)
    : IQueryHandler<ListFollowsQuery, IReadOnlyList<FollowDto>>
{
    public async Task<IReadOnlyList<FollowDto>> Handle(ListFollowsQuery query, CancellationToken cancellationToken)
    {
        var owner = await PersonalAccess.FollowerAsync(currentUser, gate, cancellationToken);
        return await cards.BuildAsync(await follows.GetByOwnerAsync(owner, cancellationToken), cancellationToken);
    }
}
