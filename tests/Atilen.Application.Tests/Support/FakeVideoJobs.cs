using Atilen.Application.Abstractions.Videos;

namespace Atilen.Application.Tests.Support;

// El registro de trabajos de vídeo: apunta el último que empezó y cómo acabó.
internal sealed class FakeVideoJobs : IVideoJobLog
{
    public string? StartedJob;
    public string? StartedLabel;
    public (bool Succeeded, string Summary, string? Error)? Finished;

    public Task<Guid?> StartedAsync(string job, string label, CancellationToken cancellationToken)
    {
        StartedJob = job;
        StartedLabel = label;
        return Task.FromResult<Guid?>(Guid.NewGuid());
    }

    public Task FinishedAsync(Guid? runId, bool succeeded, string summary, string? error, CancellationToken cancellationToken)
    {
        Finished = (succeeded, summary, error);
        return Task.CompletedTask;
    }
}
