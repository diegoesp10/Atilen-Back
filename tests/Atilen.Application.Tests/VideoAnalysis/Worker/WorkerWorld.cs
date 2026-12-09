using Atilen.Application.Abstractions.Videos;
using Atilen.Application.Videos.Analysis;
using Atilen.Infrastructure.Videos.AnalysisWorker;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Atilen.Application.Tests.VideoAnalysis.Worker;

// El trabajador con su API, su analizador y su carpeta de pruebas, con los tiempos acortados.
internal sealed class WorkerWorld
{
    internal static async Task WaitFor(Func<bool> condition, CancellationToken cancellationToken = default)
    {
        var limit = DateTime.UtcNow.AddSeconds(15);
        while (!condition())
        {
            if (DateTime.UtcNow > limit) throw new TimeoutException("No llegó a pasar a tiempo");
            await Task.Delay(20, cancellationToken);
        }
    }

    public static readonly AnalysisWorkerTimings Fast = new()
    {
        Heartbeat = TimeSpan.FromMilliseconds(50),
        Control = TimeSpan.FromMilliseconds(20),
        MinReportGap = TimeSpan.Zero,
        Progress = TimeSpan.FromMilliseconds(50),
        Request = TimeSpan.FromSeconds(5),
        DownloadStall = TimeSpan.FromSeconds(2),
        DownloadAttempts = 3,
        RetryFirst = TimeSpan.FromMilliseconds(10),
        RetryMax = TimeSpan.FromMilliseconds(50),
        ResultPatience = TimeSpan.FromSeconds(5),
        FailurePatience = TimeSpan.FromSeconds(5),
        ReleasePatience = TimeSpan.FromSeconds(2),
        KeyRejected = TimeSpan.FromMilliseconds(50),
    };

    public readonly FakeAnalyzerApi Api = new();
    public readonly FakeAnalyzer Analyzer = new();
    public readonly AnalyzerLocalCopies Copies;
    public readonly AnalysisJobRunner Runner;
    private readonly AnalysisWorkerOptions _options;

    public WorkerWorld(TempFolder disk)
    {
        _options = new AnalysisWorkerOptions
        {
            Server = "http://127.0.0.1:8180",
            Key = "clave",
            Directory = disk.Path,
            WorkDirectory = Path.Combine(disk.Path, "trabajador"),
            PollSeconds = 5,
        };
        Copies = new AnalyzerLocalCopies(Options.Create(_options), Api, Fast, TimeProvider.System, NullLogger<AnalyzerLocalCopies>.Instance);
        Runner = new AnalysisJobRunner(Api, Analyzer, Copies, Fast, TimeProvider.System, NullLogger<AnalysisJobRunner>.Instance);
    }

    public AnalysisWorkerService Service() =>
        new(Api, Runner, Copies, Options.Create(_options), Fast, TimeProvider.System, NullLogger<AnalysisWorkerService>.Instance);

    public static AnalyzerJob Job(long size = 4, string key = "comprimido.mp4", bool paused = false) => new(
        Guid.NewGuid(), Guid.NewGuid(), "CD Vallobín - Real Titánico (partido completo)", "CD Vallobín", "Real Titánico", 100m, 64m, null, paused, 1,
        new AnalyzerVideoFile(key, size, "video/mp4", "/media/videos/x/analysis/download?expires=1&signature=a", DateTimeOffset.UtcNow.AddHours(6)),
        Guid.NewGuid());
}
