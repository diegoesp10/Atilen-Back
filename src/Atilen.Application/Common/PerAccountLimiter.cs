namespace Atilen.Application.Common;

// Lo que puede hacer una misma cuenta: una vez cada MinInterval y, como mucho, MaxPerWindow veces en Window. Vive en
// memoria: tras un reinicio empieza de cero.
internal abstract class PerAccountLimiter(TimeProvider clock, TimeSpan minInterval, TimeSpan window, int maxPerWindow)
{
    private const int CleanupEvery = 200;

    private readonly Lock _lock = new();
    private readonly Dictionary<Guid, List<DateTimeOffset>> _used = [];
    private int _calls;

    public bool TryAcquire(Guid userId) => TryAcquire(userId, out _);

    // Si no puede, cuánto falta para que pueda.
    public bool TryAcquire(Guid userId, out TimeSpan retryAfter)
    {
        var now = clock.GetUtcNow();
        lock (_lock)
        {
            if (++_calls % CleanupEvery == 0) Cleanup(now);

            if (!_used.TryGetValue(userId, out var times)) _used[userId] = times = [];
            times.RemoveAll(at => now - at >= window);

            retryAfter = TimeSpan.Zero;
            if (times.Count >= maxPerWindow) retryAfter = times[0] + window - now;
            else if (times.Count > 0 && now - times[^1] < minInterval) retryAfter = times[^1] + minInterval - now;
            if (retryAfter > TimeSpan.Zero) return false;

            times.Add(now);
            return true;
        }
    }

    private void Cleanup(DateTimeOffset now)
    {
        foreach (var userId in _used.Where(e => e.Value.All(at => now - at >= window)).Select(e => e.Key).ToList())
            _used.Remove(userId);
    }
}
