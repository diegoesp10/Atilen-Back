using Atilen.Domain.Videos;

namespace Atilen.Application.Tests.Support;

internal sealed class FakeVideoStore : IMatchVideoStore
{
    public readonly List<MatchVideo> Items = [];
    public readonly HashSet<Guid> DeletedIds = [];

    public Task<MatchVideo?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) => Task.FromResult(Items.FirstOrDefault(v => v.Id == id));
    public Task<IReadOnlyList<MatchVideo>> GetByMatchAsync(Guid matchId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<MatchVideo>>(Items.Where(v => v.MatchId == matchId && !v.IsDeleted).ToList());
    public Task<IReadOnlyList<MatchVideo>> GetBySquadsAsync(IEnumerable<Guid> squadIds, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<IReadOnlyList<MatchVideo>> GetByTeamsAsync(IReadOnlyCollection<Guid> teamIds, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<IReadOnlyDictionary<Guid, long>> SizeByTeamAsync(IReadOnlyCollection<Guid>? teamIds, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<IReadOnlyList<MatchVideo>> GetAllAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<MatchVideo>>(Items.Where(v => !v.IsDeleted).ToList());
    public void Add(MatchVideo video) => Items.Add(video);
    public Task<MatchVideo?> GetNextPendingAsync(int maxAttempts, CancellationToken cancellationToken = default) =>
        Task.FromResult(Items.Where(v => v.AwaitsProcessing(maxAttempts)).OrderBy(v => v.UploadedAt).FirstOrDefault());
    public Task<IReadOnlyList<MatchVideo>> GetProcessingAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<MatchVideo>>(Items.Where(v => v.Status == VideoStatus.Processing).ToList());
    public Task<bool> IsDeletedAsync(Guid id, CancellationToken cancellationToken = default) => Task.FromResult(DeletedIds.Contains(id));
    // Necesita las plantillas: se prueba contra SQL (DataRetentionSqlTests).
    public Task<IReadOnlyList<MatchVideo>> GetLiveOfSquadsClosedBeforeAsync(DateTimeOffset cutoff, int max, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();
    public Task<IReadOnlyList<MatchVideoProgress>> GetProgressAsync(Guid matchId, IReadOnlyCollection<Guid> videoIds, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<MatchVideoProgress>>(Items.Where(v => v.MatchId == matchId && !v.IsDeleted && videoIds.Contains(v.Id))
            .Select(v => new MatchVideoProgress(v.Id, v.Status, v.ProcessingProgress)).ToList());
}
