using Microsoft.EntityFrameworkCore;
using Atilen.Domain.Highlights;

namespace Atilen.Infrastructure.Persistence.Stores;

internal sealed class HighlightClipStore(AppDbContext db) : IHighlightClipStore
{
    public Task<HighlightClip?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        db.HighlightClips.FirstOrDefaultAsync(c => c.Id == id, cancellationToken);

    public async Task<IReadOnlyList<HighlightClip>> GetByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken = default)
    {
        var list = ids.Distinct().ToList();
        if (list.Count == 0) return [];
        return await db.HighlightClips.Where(c => list.Contains(c.Id)).ToListAsync(cancellationToken);
    }

    public Task<HighlightClip?> FindAsync(Guid videoId, decimal startSeconds, decimal endSeconds, CancellationToken cancellationToken = default) =>
        db.HighlightClips.FirstOrDefaultAsync(c => c.VideoId == videoId && c.StartSeconds == startSeconds && c.EndSeconds == endSeconds, cancellationToken);

    public Task<HighlightClip?> GetNextPendingAsync(int maxAttempts, CancellationToken cancellationToken = default) =>
        db.HighlightClips
            .Where(c => c.Status == HighlightClipStatus.Pending && c.Attempts < maxAttempts)
            .OrderBy(c => c.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<HighlightClip>> GetRenderingAsync(CancellationToken cancellationToken = default) =>
        await db.HighlightClips.Where(c => c.Status == HighlightClipStatus.Rendering).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<HighlightClip>> GetUnusedAsync(DateTimeOffset olderThan, int take, CancellationToken cancellationToken = default) =>
        await db.HighlightClips
            .Where(c => c.CreatedAt < olderThan && c.Status != HighlightClipStatus.Rendering && !db.Highlights.Any(h => h.ClipId == c.Id))
            .OrderBy(c => c.CreatedAt)
            .Take(take)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyDictionary<Guid, long>> SizeByTeamAsync(IReadOnlyCollection<Guid>? teamIds, CancellationToken cancellationToken = default)
    {
        var query = db.HighlightClips.AsNoTracking().Where(c => c.Status == HighlightClipStatus.Ready);
        if (teamIds is not null)
        {
            var list = teamIds.Distinct().ToList();
            if (list.Count == 0) return new Dictionary<Guid, long>();
            query = query.Where(c => list.Contains(c.TeamId));
        }
        return await query
            .GroupBy(c => c.TeamId)
            .Select(g => new { TeamId = g.Key, Size = g.Sum(c => c.SizeBytes) })
            .ToDictionaryAsync(x => x.TeamId, x => x.Size, cancellationToken);
    }

    public async Task<int> CountByTeamsAsync(IReadOnlyCollection<Guid> teamIds, CancellationToken cancellationToken = default)
    {
        var list = teamIds.Distinct().ToList();
        if (list.Count == 0) return 0;
        return await db.HighlightClips.CountAsync(c => c.Status == HighlightClipStatus.Ready && list.Contains(c.TeamId), cancellationToken);
    }

    public async Task<IReadOnlyList<string>> GetStorageKeysAsync(CancellationToken cancellationToken = default) =>
        await db.HighlightClips.AsNoTracking().Where(c => c.StorageKey != null).Select(c => c.StorageKey!).ToListAsync(cancellationToken);

    public Task<HighlightPoster?> GetPosterAsync(Guid clipId, CancellationToken cancellationToken = default) =>
        db.HighlightPosters.AsNoTracking().FirstOrDefaultAsync(p => p.ClipId == clipId, cancellationToken);

    public void Add(HighlightClip clip) => db.HighlightClips.Add(clip);

    public void AddPoster(HighlightPoster poster) => db.HighlightPosters.Add(poster);

    public void Remove(HighlightClip clip) => db.HighlightClips.Remove(clip);
}

internal sealed class HighlightStore(AppDbContext db) : IHighlightStore
{
    public Task<Highlight?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        db.Highlights.FirstOrDefaultAsync(h => h.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Highlight>> GetByOwnerAsync(Guid ownerUserId, CancellationToken cancellationToken = default) =>
        await db.Highlights.Where(h => h.OwnerUserId == ownerUserId).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Highlight>> GetByClipAsync(Guid clipId, CancellationToken cancellationToken = default) =>
        await db.Highlights.Where(h => h.ClipId == clipId).ToListAsync(cancellationToken);

    public Task<int> CountByOwnerAsync(Guid ownerUserId, CancellationToken cancellationToken = default) =>
        db.Highlights.CountAsync(h => h.OwnerUserId == ownerUserId, cancellationToken);

    public Task<bool> AnyForClipAsync(Guid clipId, CancellationToken cancellationToken = default) =>
        db.Highlights.AnyAsync(h => h.ClipId == clipId, cancellationToken);

    public void Add(Highlight highlight) => db.Highlights.Add(highlight);

    public void Remove(Highlight highlight) => db.Highlights.Remove(highlight);
}
