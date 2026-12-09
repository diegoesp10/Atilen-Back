using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Competitions;
using Atilen.Domain.Referees;
using FluentValidation;

namespace Atilen.Application.Referees;

// Los árbitros se buscan siempre dentro de una categoría: la categoría manda en el listado.
// Take: solo los primeros en ese orden (la portada y el panel enseñan 5 o 3 de una categoría que puede tener 150).
public sealed record ListRefereesQuery(
    string Category, OfficialDuty? Duty = null, string? Search = null, RefereeSort? Sort = null, SortOrder? Order = null, int? Take = null)
    : IQuery<RefereeCategoryListDto>;

internal sealed class ListRefereesHandler(IRefereeStore referees, ICompetitionStore competitions, ITerritoryStore territories, PublicDataCache cache)
    : IQueryHandler<ListRefereesQuery, RefereeCategoryListDto>
{
    public async Task<RefereeCategoryListDto> Handle(ListRefereesQuery query, CancellationToken cancellationToken)
    {
        var key = RefereeCategories.Key(query.Category ?? string.Empty);
        var search = NameNormalizer.Normalize(query.Search);
        var stats = await RefereeStats.GetAsync(referees, competitions, territories, cache, cancellationToken);
        var people = stats.People;
        var inCategory = stats.Appearances.Where(a => a.Category.Key == key).ToList();
        if (inCategory.Count == 0) throw new NotFoundException(ErrorCode.RefereeCategoryNotFound, query.Category ?? string.Empty);

        var category = RefereeCategories.ToDto(inCategory[0].Category, inCategory, stats.CompetitionIds.GetValueOrDefault(key) ?? []);
        var rows = inCategory
            .Where(a => (query.Duty is null || a.Duty == query.Duty) && people.ContainsKey(a.RefereeId))
            .Where(a => search.Length == 0 || people[a.RefereeId].NormalizedName.Contains(search, StringComparison.Ordinal))
            .GroupBy(a => (a.RefereeId, a.Duty))
            .Select(g =>
            {
                var scored = g.Sum(a => a.Scored);
                return new RefereeSummaryDto(
                    g.Key.RefereeId, people[g.Key.RefereeId].Name, category.Key, category.Name, g.Key.Duty,
                    g.Select(a => a.MatchId).Distinct().Count(), scored, scored == 0 ? null : Math.Round((double)g.Sum(a => a.ScoreSum) / scored, 2),
                    g.Max(a => a.KickoffAt));
            });

        var sort = query.Sort ?? RefereeSort.Average;
        var order = query.Order ?? (sort == RefereeSort.Name ? SortOrder.Asc : SortOrder.Desc);
        var sorted = RefereeSorting.Apply(rows, sort, order);
        return new RefereeCategoryListDto(category, query.Duty, sort, order, query.Take is > 0 and var take ? sorted.Take(take).ToList() : sorted);
    }
}

// Orden del listado de una categoría. Por nota, los que aún no tienen ninguna van siempre al final; los empates se
// deshacen por notas, partidos y nombre.
internal static class RefereeSorting
{
    private static readonly StringComparer Names = StringComparer.Create(System.Globalization.CultureInfo.GetCultureInfo("es-ES"), ignoreCase: true);

    public static IReadOnlyList<RefereeSummaryDto> Apply(IEnumerable<RefereeSummaryDto> rows, RefereeSort sort, SortOrder order)
    {
        var desc = order == SortOrder.Desc;
        IOrderedEnumerable<RefereeSummaryDto> sorted = sort switch
        {
            RefereeSort.Ratings => By(rows, r => r.Ratings, desc).ThenByDescending(r => r.Average ?? -1),
            RefereeSort.Matches => By(rows, r => r.Matches, desc).ThenByDescending(r => r.Average ?? -1),
            RefereeSort.Name => desc ? rows.OrderByDescending(r => r.Name, Names) : rows.OrderBy(r => r.Name, Names),
            RefereeSort.LastMatch => By(rows.OrderByDescending(r => r.LastMatchAt.HasValue), r => r.LastMatchAt, desc),
            _ => By(rows.OrderByDescending(r => r.Average.HasValue), r => r.Average, desc),
        };
        return sorted.ThenByDescending(r => r.Ratings).ThenByDescending(r => r.Matches).ThenBy(r => r.Name, Names).ToList();
    }

    private static IOrderedEnumerable<T> By<T, TKey>(IEnumerable<T> items, Func<T, TKey> key, bool desc) =>
        desc ? items.OrderByDescending(key) : items.OrderBy(key);

    private static IOrderedEnumerable<T> By<T, TKey>(IOrderedEnumerable<T> items, Func<T, TKey> key, bool desc) =>
        desc ? items.ThenByDescending(key) : items.ThenBy(key);
}
