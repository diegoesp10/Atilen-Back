using Atilen.Domain.Highlights;

namespace Atilen.Application.Tests.Highlights;

public sealed class MemoryClips : IHighlightClipStore
{
    public List<HighlightClip> Items { get; } = [];
    public MemoryHighlights Holders { get; set; } = null!;
    // Las notas a los árbitros cuyas jugadas usan los recortes.
    internal InMemoryRefereeStore? Ratings { get; set; }
    public Dictionary<Guid, HighlightPoster> Posters { get; } = [];

    public Task<HighlightClip?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) => Task.FromResult(Items.FirstOrDefault(c => c.Id == id));

    public Task<IReadOnlyList<HighlightClip>> GetByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<HighlightClip>>(Items.Where(c => ids.Contains(c.Id)).ToList());

    public Task<HighlightClip?> FindAsync(Guid videoId, decimal startSeconds, decimal endSeconds, CancellationToken cancellationToken = default) =>
        Task.FromResult(Items.FirstOrDefault(c => c.VideoId == videoId && c.StartSeconds == startSeconds && c.EndSeconds == endSeconds));

    public Task<HighlightClip?> GetNextPendingAsync(int maxAttempts, CancellationToken cancellationToken = default) =>
        Task.FromResult(Items.Where(c => c.AwaitsRendering(maxAttempts)).OrderBy(c => c.CreatedAt).FirstOrDefault());

    public Task<IReadOnlyList<HighlightClip>> GetRenderingAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<HighlightClip>>(Items.Where(c => c.Status == HighlightClipStatus.Rendering).ToList());

    public Task<IReadOnlyList<HighlightClip>> GetUnusedAsync(DateTimeOffset olderThan, int take, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<HighlightClip>>(Items.Where(c => c.CreatedAt < olderThan && c.Status != HighlightClipStatus.Rendering).Take(take).ToList());

    public Task<IReadOnlyDictionary<Guid, long>> SizeByTeamAsync(IReadOnlyCollection<Guid>? teamIds, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyDictionary<Guid, long>>(Counted
            .Where(c => teamIds is null || teamIds.Contains(c.TeamId))
            .GroupBy(c => c.TeamId)
            .ToDictionary(g => g.Key, g => g.Sum(c => c.SizeBytes)));

    public Task<int> CountByTeamsAsync(IReadOnlyCollection<Guid> teamIds, CancellationToken cancellationToken = default) =>
        Task.FromResult(Counted.Count(c => teamIds.Contains(c.TeamId)));

    public Task<IReadOnlyList<CountedClip>> GetCountedByTeamsAsync(IReadOnlyCollection<Guid> teamIds, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<CountedClip>>(Counted
            .Where(c => teamIds.Contains(c.TeamId))
            .Select(c => new CountedClip(
                c,
                Holders.Items
                    .Where(h => h.ClipId == c.Id && h.CoveredByClubId is not null)
                    .OrderByDescending(h => h.OwnerCoachId is not null).ThenBy(h => h.CreatedAt)
                    .Select(h => new CountedClipHolder(h.Title, h.Kind, h.OwnerCoachId is not null, h.CreatedAt))
                    .ToList(),
                Ratings?.Ratings.Count(r => r.Clips.Any(x => x.ClipId == c.Id)) ?? 0))
            .ToList());

    public Task<bool> IsInUseAsync(Guid clipId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Holders.Items.Any(h => h.ClipId == clipId) || Attached(clipId));

    public Task<bool> CountsForClubAsync(Guid clipId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Holders.Items.Any(h => h.ClipId == clipId && h.CoveredByClubId is not null) || Attached(clipId));

    private bool Attached(Guid clipId) => Ratings?.Ratings.Any(r => r.Clips.Any(c => c.ClipId == clipId)) == true;

    private IEnumerable<HighlightClip> Counted =>
        Items.Where(c => c.IsReady && (Holders.Items.Any(h => h.ClipId == c.Id && h.CoveredByClubId is not null) || Attached(c.Id)));

    public Task<IReadOnlyList<string>> GetStorageKeysAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<string>>(Items.Where(c => c.StorageKey is not null).Select(c => c.StorageKey!).ToList());

    public Task<HighlightPoster?> GetPosterAsync(Guid clipId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Posters.GetValueOrDefault(clipId));

    public void Add(HighlightClip clip) => Items.Add(clip);

    public void AddPoster(HighlightPoster poster) => Posters[poster.ClipId] = poster;

    public void Remove(HighlightClip clip) => Items.Remove(clip);
}
