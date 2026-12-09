using Atilen.Application.Videos.Analysis;
using Atilen.Infrastructure.Videos.AnalysisWorker;

namespace Atilen.Application.Tests.VideoAnalysis.Worker;

// El servidor visto desde el trabajador: apunta lo que le llega y contesta lo que diga cada prueba.
internal sealed class FakeAnalyzerApi : IAnalyzerApi
{
    private readonly Lock _lock = new();
    private readonly List<AnalyzerReport> _reports = [];
    private int _downloads;
    private int _completeCalls;
    private int _forgotten;
    private bool? _firstFresh;

    public Func<AnalyzerReport, AnalyzerCommand> Answer = _ => AnalyzerCommand.Continue;
    public readonly Queue<Exception> ReportFailures = new();
    public readonly Queue<Exception> CompleteFailures = new();
    public readonly Queue<Exception> DownloadFailures = new();
    public readonly Queue<AnalyzerJob> Jobs = new();
    public readonly List<AnalyzerResult> Results = [];
    public readonly List<AnalyzerFailure> Failures = [];
    public readonly List<AnalyzerRelease> Releases = [];
    public readonly List<IReadOnlyList<Guid>> GoneAsked = [];
    public Func<IReadOnlyList<Guid>, IReadOnlyList<Guid>> Gone = _ => [];
    public byte[] VideoBytes = [1, 2, 3, 4];
    public bool DownloadGone;

    public int Downloads => Volatile.Read(ref _downloads);
    public int CompleteCalls => Volatile.Read(ref _completeCalls);
    public int Forgotten => Volatile.Read(ref _forgotten);
    public bool? FirstFresh { get { lock (_lock) return _firstFresh; } }

    public IReadOnlyList<AnalyzerReport> ReportsCopy
    {
        get { lock (_lock) return _reports.ToList(); }
    }

    public IReadOnlyList<string> LogLines => ReportsCopy.SelectMany(r => r.Log ?? []).ToList();

    public Task<AnalyzerHeartbeatResponse> HeartbeatAsync(AnalyzerHeartbeatRequest request, CancellationToken cancellationToken)
    {
        lock (_lock) _firstFresh ??= request.Fresh;
        return Task.FromResult(new AnalyzerHeartbeatResponse(0));
    }

    public Task ForgetAsync(CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _forgotten);
        return Task.CompletedTask;
    }

    public Task<AnalyzerJob?> ClaimAsync(CancellationToken cancellationToken)
    {
        lock (_lock) return Task.FromResult(Jobs.TryDequeue(out var job) ? job : null);
    }

    public Task<AnalyzerCommand> ReportAsync(Guid analysisId, AnalyzerReport report, CancellationToken cancellationToken)
    {
        lock (_lock)
        {
            if (ReportFailures.TryDequeue(out var failure)) return Task.FromException<AnalyzerCommand>(failure);
            _reports.Add(report);
        }
        return Task.FromResult(Answer(report));
    }

    public Task<bool> CompleteAsync(Guid analysisId, AnalyzerResult result, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _completeCalls);
        lock (_lock)
        {
            if (CompleteFailures.TryDequeue(out var failure)) return Task.FromException<bool>(failure);
            Results.Add(result);
        }
        return Task.FromResult(true);
    }

    public Task<bool> FailAsync(Guid analysisId, AnalyzerFailure failure, CancellationToken cancellationToken)
    {
        lock (_lock) Failures.Add(failure);
        return Task.FromResult(true);
    }

    public Task<bool> ReleaseAsync(Guid analysisId, AnalyzerRelease release, CancellationToken cancellationToken)
    {
        lock (_lock) Releases.Add(release);
        return Task.FromResult(true);
    }

    public Task<IReadOnlyList<Guid>> GoneAsync(IReadOnlyList<Guid> videoIds, CancellationToken cancellationToken)
    {
        lock (_lock) GoneAsked.Add(videoIds.ToList());
        return Task.FromResult(Gone(videoIds));
    }

    // Como la descarga de verdad: sigue donde se quedó el archivo .part; con un fallo pendiente, se corta a la mitad.
    public Task<long> DownloadAsync(AnalyzerJob job, string partPath, Action<long>? progress, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _downloads);
        if (DownloadGone) return Task.FromException<long>(new AnalyzerJobGoneException());

        var existing = File.Exists(partPath) ? (int)new FileInfo(partPath).Length : 0;
        var rest = VideoBytes[existing..];
        Exception? failure;
        lock (_lock) DownloadFailures.TryDequeue(out failure);
        using (var file = new FileStream(partPath, FileMode.Append))
            file.Write(failure is null ? rest : rest[..(rest.Length / 2)]);
        if (failure is not null) return Task.FromException<long>(failure);

        progress?.Invoke(VideoBytes.Length);
        return Task.FromResult((long)VideoBytes.Length);
    }
}
