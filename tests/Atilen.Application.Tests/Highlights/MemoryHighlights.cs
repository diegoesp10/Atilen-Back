using Atilen.Domain.Highlights;

namespace Atilen.Application.Tests.Highlights;

public sealed class MemoryHighlights : IHighlightStore
{
    public List<Highlight> Items { get; } = [];
    public MemoryClips Clips { get; set; } = null!;

    public Task<Highlight?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) => Task.FromResult(Items.FirstOrDefault(h => h.Id == id));

    public Task<IReadOnlyList<Highlight>> GetByOwnerAsync(Guid ownerUserId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Highlight>>(Items.Where(h => h.OwnerUserId == ownerUserId).ToList());

    public Task<IReadOnlyList<Highlight>> GetByClipAsync(Guid clipId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Highlight>>(Items.Where(h => h.ClipId == clipId).ToList());

    public Task<IReadOnlyDictionary<Guid, HighlightCount>> CountAsync(
        IReadOnlyCollection<Guid> ownerUserIds, Guid? clubId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyDictionary<Guid, HighlightCount>>(ownerUserIds.Distinct().ToDictionary(id => id, id => new HighlightCount(
            Items.Count(h => h.OwnerUserId == id), Items.Count(h => h.OwnerUserId == id && clubId is not null && h.CoveredByClubId == clubId))));

    public Task<HighlightClubCover> CountCoveredByClubAsync(Guid clubId, CancellationToken cancellationToken = default) =>
        Task.FromResult(new HighlightClubCover(
            Items.Count(h => h.CoveredByClubId == clubId && h.OwnerPlayerId is not null),
            Items.Count(h => h.CoveredByClubId == clubId && h.OwnerPlayerId is null)));

    public Task<IReadOnlyList<Highlight>> GetCoveredByClubAsync(Guid ownerPlayerId, Guid clubId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Highlight>>(Items.Where(h => h.OwnerPlayerId == ownerPlayerId && h.CoveredByClubId == clubId).ToList());

    public Task<IReadOnlyList<Highlight>> GetOfPlayersByTeamsAsync(IReadOnlyCollection<Guid> teamIds, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Highlight>>(Items
            .Where(h => h.OwnerPlayerId is not null && Clips.Items.Any(c => c.Id == h.ClipId && teamIds.Contains(c.TeamId)))
            .ToList());

    public void Add(Highlight highlight) => Items.Add(highlight);

    public void Remove(Highlight highlight) => Items.Remove(highlight);
}
