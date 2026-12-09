using Atilen.Application.Videos.Analysis;
using Atilen.Domain.Videos;

namespace Atilen.Application.Tests.Support;

internal sealed class FakeAnalysisStore : IMatchVideoAnalysisStore
{
    public readonly List<MatchVideoAnalysis> Items = [];
    public readonly Dictionary<Guid, List<VideoAnalysisCrop>> Crops = [];
    public FakeVideoStore? Videos;

    public Task<MatchVideoAnalysis?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) => Task.FromResult(Items.FirstOrDefault(a => a.Id == id));
    public Task<MatchVideoAnalysis?> GetByVideoAsync(Guid videoId, CancellationToken cancellationToken = default) => Task.FromResult(Items.FirstOrDefault(a => a.VideoId == videoId));
    public Task<IReadOnlyList<MatchVideoAnalysis>> GetByVideosAsync(IEnumerable<Guid> videoIds, CancellationToken cancellationToken = default)
    {
        var ids = videoIds.ToHashSet();
        return Task.FromResult<IReadOnlyList<MatchVideoAnalysis>>(Items.Where(a => ids.Contains(a.VideoId)).ToList());
    }
    public void Add(MatchVideoAnalysis analysis) => Items.Add(analysis);
    public void Remove(MatchVideoAnalysis analysis) => Items.Remove(analysis);
    public Task<MatchVideoAnalysis?> GetNextPendingAsync(int maxAttempts, CancellationToken cancellationToken = default) =>
        Task.FromResult(Items
            .Where(a => a.Status == VideoAnalysisStatus.Pending && a.Attempts < maxAttempts && Videos?.Items.Any(v => v.Id == a.VideoId && !v.IsDeleted) != false)
            .OrderBy(a => a.RequestedAt).FirstOrDefault());
    public Task<IReadOnlyList<MatchVideoAnalysis>> GetRunningAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<MatchVideoAnalysis>>(Items.Where(a => a.IsWorking).ToList());
    public Task SaveResultAsync(Guid analysisId, IReadOnlyCollection<VideoAnalysisCrop> crops, CancellationToken cancellationToken = default)
    {
        Crops[analysisId] = crops.ToList();
        return Task.CompletedTask;
    }
    public Task<bool> DiscardChangesAsync(MatchVideoAnalysis analysis, CancellationToken cancellationToken = default) => Task.FromResult(Items.Contains(analysis));
    public Task<byte[]?> GetCropAsync(Guid analysisId, int tracklet, CancellationToken cancellationToken = default) =>
        Task.FromResult(Crops.GetValueOrDefault(analysisId)?.FirstOrDefault(c => c.Tracklet == tracklet)?.Content);
    public readonly Dictionary<Guid, VideoAnalysisDiagnostics> Diagnostics = [];
    public Task SetDiagnosticsAsync(Guid analysisId, int attempt, string text, DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        if (Diagnostics.TryGetValue(analysisId, out var existing)) existing.Replace(attempt, text, now);
        else Diagnostics[analysisId] = new VideoAnalysisDiagnostics(analysisId, attempt, text, now);
        return Task.CompletedTask;
    }
    public Task<VideoAnalysisDiagnostics?> GetDiagnosticsAsync(Guid analysisId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Diagnostics.GetValueOrDefault(analysisId));
    public Task<IReadOnlySet<int>> GetCropTrackletsAsync(Guid analysisId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlySet<int>>((Crops.GetValueOrDefault(analysisId) ?? []).Select(c => c.Tracklet).ToHashSet());
    public Task<IReadOnlyList<VideoAnalysisStampRow>> GetStampRowsAsync(Guid squadId, Guid matchId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<VideoAnalysisStampRow>>((Videos?.Items ?? [])
            .Where(v => v.SquadId == squadId && v.MatchId == matchId && !v.IsDeleted)
            .Select(v => VideoAnalysisStamp.Row(v, Items.FirstOrDefault(a => a.VideoId == v.Id)))
            .ToList());
}
