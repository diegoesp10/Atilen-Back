using Atilen.Application.Abstractions.Messaging;
using Atilen.Domain.Privacy;

namespace Atilen.Application.Privacy.Deletion;

// Las bajas que ya han cumplido sus 30 días, para que el trabajo de los plazos las cumpla una a una.
public sealed record ListDueAccountDeletionsQuery(int Max) : IQuery<IReadOnlyList<Guid>>;

internal sealed class ListDueAccountDeletionsHandler(IAccountDeletionStore deletions, TimeProvider clock)
    : IQueryHandler<ListDueAccountDeletionsQuery, IReadOnlyList<Guid>>
{
    public Task<IReadOnlyList<Guid>> Handle(ListDueAccountDeletionsQuery query, CancellationToken cancellationToken) =>
        deletions.GetDueIdsAsync(clock.GetUtcNow(), Math.Max(1, query.Max), cancellationToken);
}
