using Atilen.Domain.Videos;

namespace Atilen.Application.Tests.VideoAnalysis;

internal sealed class FakeAnalyzerHeartbeats : IVideoAnalyzerHeartbeatStore
{
    public DateTimeOffset? LastSeen;

    public Task BeatAsync(string workerId, DateTimeOffset startedAt, DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        LastSeen = now;
        return Task.CompletedTask;
    }
    public Task<DateTimeOffset?> LastSeenAsync(CancellationToken cancellationToken = default) => Task.FromResult(LastSeen);
    public Task RemoveAsync(string workerId, CancellationToken cancellationToken = default)
    {
        LastSeen = null;
        return Task.CompletedTask;
    }
}
