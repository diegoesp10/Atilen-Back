using Atilen.Application.Abstractions.Messaging;
using Atilen.Domain.Squads;

namespace Atilen.Application.Squads.Injuries;

public sealed record ListBodySitesQuery : IQuery<IReadOnlyList<BodySiteDto>>;

// Todos, también los retirados (marcados): una lesión que ya tiene uno lo sigue enseñando y se corrige con él.
internal sealed class ListBodySitesHandler(IBodySiteStore sites) : IQueryHandler<ListBodySitesQuery, IReadOnlyList<BodySiteDto>>
{
    public async Task<IReadOnlyList<BodySiteDto>> Handle(ListBodySitesQuery query, CancellationToken cancellationToken) =>
        BodySiteCatalog.Sorted(await sites.GetAllAsync(cancellationToken)).Select(InjuryMapper.ToDto).ToList();
}
