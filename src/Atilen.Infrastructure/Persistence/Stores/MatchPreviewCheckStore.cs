using Atilen.Domain.Matches;
using Microsoft.EntityFrameworkCore;

namespace Atilen.Infrastructure.Persistence.Stores;

internal sealed class MatchPreviewCheckStore(AppDbContext db) : IMatchPreviewCheckStore
{
    public async Task<IReadOnlyList<MatchPreviewCheck>> GetAllAsync(CancellationToken cancellationToken = default) =>
        await db.MatchPreviewChecks.ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<MatchPreviewCheck>> GetBySeasonsAsync(IEnumerable<Guid> seasonIds, CancellationToken cancellationToken = default)
    {
        var list = seasonIds.Distinct().ToList();
        if (list.Count == 0) return [];

        return await db.MatchPreviewChecks.AsNoTracking()
            .Where(c => list.Contains(c.SeasonId))
            .ToListAsync(cancellationToken);
    }

    public void Add(MatchPreviewCheck check) => db.MatchPreviewChecks.Add(check);

    public void Remove(MatchPreviewCheck check) => db.MatchPreviewChecks.Remove(check);
}
