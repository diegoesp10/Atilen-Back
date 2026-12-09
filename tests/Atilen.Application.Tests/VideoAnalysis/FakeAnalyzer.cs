using Atilen.Application.Abstractions.Videos;

namespace Atilen.Application.Tests.VideoAnalysis;

internal sealed class FakeAnalyzer : IVideoAnalyzer
{
    public VideoAnalysisRun? Run;
    public Exception? Failure;
    public VideoAnalysisUpdate[] Updates = [];
    public Func<VideoAnalysisControl, CancellationToken, Task>? WhileRunning;
    public VideoAnalysisRequest? Request;
    public VideoAnalyzerIdentity? Identity = new("Ojeador", "2.4.0");

    public VideoAnalyzerIdentity? Identify() => Identity;

    public async Task<VideoAnalysisRun> AnalyzeAsync(VideoAnalysisRequest request, Func<VideoAnalysisUpdate, CancellationToken, Task> report,
        VideoAnalysisControl control, CancellationToken cancellationToken)
    {
        Request = request;
        cancellationToken.ThrowIfCancellationRequested();
        if (Failure is not null) throw Failure;
        foreach (var update in Updates)
            await report(update, cancellationToken);
        if (WhileRunning is not null) await WhileRunning(control, cancellationToken);
        return Run ?? throw new InvalidOperationException("Sin resultado");
    }
}
