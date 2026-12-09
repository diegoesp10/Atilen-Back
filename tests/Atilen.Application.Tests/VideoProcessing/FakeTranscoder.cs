using Atilen.Application.Abstractions.Videos;

namespace Atilen.Application.Tests.VideoProcessing;

internal sealed class FakeTranscoder : IVideoTranscoder
{
    public VideoProbe Probe = null!;
    public TranscodeResult? Result;
    public Exception? Failure;
    public int[] ProgressSteps = [];
    public Action? BeforeProgress;
    public Action? OnTranscode;
    public bool TranscodeCalled;

    public bool IsAvailable => true;

    public string? Source;
    public long SampledBps = 2_000_000;
    public string? SampledFrom;
    public IReadOnlyList<double> SampleStarts = [];
    public bool UnreadableLinks;
    public readonly List<string> Probed = [];

    public Task<VideoProbe> ProbeAsync(string source, CancellationToken cancellationToken)
    {
        Probed.Add(source);
        if (UnreadableLinks && source.StartsWith("https://", StringComparison.Ordinal))
            throw new VideoTranscodeException("ffprobe devolvió 1: (enlace del almacén) Server returned 403 Forbidden");
        return Task.FromResult(Probe);
    }

    public Task<long> SampleBitrateAsync(string source, string workFile, TranscodeProfile profile, IReadOnlyList<double> starts, double seconds, CancellationToken cancellationToken)
    {
        SampledFrom = source;
        SampleStarts = starts;
        return Task.FromResult(SampledBps);
    }

    public async Task<TranscodeResult> TranscodeAsync(string source, string output, TranscodeProfile profile, Func<int, CancellationToken, Task> progress, CancellationToken cancellationToken)
    {
        Source = source;
        TranscodeCalled = true;
        OnTranscode?.Invoke();
        cancellationToken.ThrowIfCancellationRequested();
        if (Failure is not null) throw Failure;
        foreach (var step in ProgressSteps)
        {
            BeforeProgress?.Invoke();
            await progress(step, cancellationToken);
        }
        return Result ?? throw new InvalidOperationException("Sin resultado");
    }
}
