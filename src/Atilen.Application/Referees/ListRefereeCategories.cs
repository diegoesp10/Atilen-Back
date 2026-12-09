using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Domain.Competitions;
using Atilen.Domain.Referees;

namespace Atilen.Application.Referees;

public sealed record ListRefereeCategoriesQuery : IQuery<IReadOnlyList<RefereeCategoryDto>>;

internal sealed class ListRefereeCategoriesHandler(IRefereeStore referees, ICompetitionStore competitions, ITerritoryStore territories, PublicDataCache cache)
    : IQueryHandler<ListRefereeCategoriesQuery, IReadOnlyList<RefereeCategoryDto>>
{
    public async Task<IReadOnlyList<RefereeCategoryDto>> Handle(ListRefereeCategoriesQuery query, CancellationToken cancellationToken)
    {
        var stats = await RefereeStats.GetAsync(referees, competitions, territories, cache, cancellationToken);
        var groups = stats.Appearances.GroupBy(a => a.Category.Key).Select(g => (Category: g.First().Category, Items: g.ToList()));
        return RefereeCategories.Ordered(groups, g => g.Category)
            .Select(g => RefereeCategories.ToDto(g.Category, g.Items, stats.CompetitionIds.GetValueOrDefault(g.Category.Key) ?? []))
            .ToList();
    }
}
