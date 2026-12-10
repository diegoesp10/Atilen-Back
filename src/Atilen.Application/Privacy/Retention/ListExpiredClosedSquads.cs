using Atilen.Application.Abstractions.Messaging;
using Atilen.Domain.Privacy;
using Atilen.Domain.Squads;

namespace Atilen.Application.Privacy.Retention;

// Las plantillas que llevan cerradas más de un año (su club se dio de baja y no ha vuelto), para que el trabajo de los
// plazos las borre una a una.
public sealed record ListExpiredClosedSquadsQuery(int Max) : IQuery<IReadOnlyList<Guid>>;

internal sealed class ListExpiredClosedSquadsHandler(ISquadStore squads, TimeProvider clock)
    : IQueryHandler<ListExpiredClosedSquadsQuery, IReadOnlyList<Guid>>
{
    public Task<IReadOnlyList<Guid>> Handle(ListExpiredClosedSquadsQuery query, CancellationToken cancellationToken) =>
        squads.GetIdsClosedBeforeAsync(clock.GetUtcNow() - RetentionPeriods.ClosedClub, Math.Max(1, query.Max), cancellationToken);
}
