namespace Atilen.Domain.Videos;

public interface IVideoAnalyzerHeartbeatStore
{
    Task BeatAsync(string workerId, DateTimeOffset startedAt, DateTimeOffset now, CancellationToken cancellationToken = default);
    Task<DateTimeOffset?> LastSeenAsync(CancellationToken cancellationToken = default);
    Task RemoveAsync(string workerId, CancellationToken cancellationToken = default);
}
