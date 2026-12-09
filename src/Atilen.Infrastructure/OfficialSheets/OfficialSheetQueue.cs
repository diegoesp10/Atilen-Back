using System.Collections.Concurrent;
using System.Threading.Channels;
using Atilen.Application.OfficialSheets;
using Atilen.Infrastructure.OfficialSheets.Asturfutbol;
using Atilen.Infrastructure.RealData;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Atilen.Infrastructure.OfficialSheets;

// Las actas que piden los usuarios. Si este proceso no es el que descarga los datos reales, la petición va a la cola
// compartida (SheetDownloads de la base de datos reales) y la atiende el entorno que descarga.
internal sealed class OfficialSheetQueue(
    IServiceScopeFactory scopes,
    IRealDataLease lease,
    IOptions<OfficialSheetOptions> options,
    TimeProvider clock,
    ILogger<OfficialSheetQueue> logger) : IOfficialSheetQueue, ISheetDownloadSignal
{
    private static readonly TimeSpan ForwardAgain = TimeSpan.FromMinutes(10);

    private readonly Lock _batchLock = new();
    private TaskCompletionSource _batch = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private readonly Channel<Guid> _channel = Channel.CreateUnbounded<Guid>(new UnboundedChannelOptions { SingleReader = true });
    private readonly ConcurrentDictionary<Guid, byte> _queued = new();
    private readonly ConcurrentDictionary<Guid, DateTimeOffset> _forwarded = new();

    public bool Enqueue(Guid matchId)
    {
        if (lease.IsHeld) return _queued.TryAdd(matchId, 0) && _channel.Writer.TryWrite(matchId);

        var now = clock.GetUtcNow();
        if (!options.Value.Enabled || (_forwarded.TryGetValue(matchId, out var at) && now - at < ForwardAgain)) return false;
        _forwarded[matchId] = now;
        _ = ForwardAsync(matchId, now);
        return true;
    }

    private async Task ForwardAsync(Guid matchId, DateTimeOffset now)
    {
        try
        {
            using var scope = scopes.CreateRealDataScope();
            await scope.ServiceProvider.GetRequiredService<ISheetDownloadStore>().RequestAsync([matchId], now, CancellationToken.None);
        }
        catch (Exception ex)
        {
            _forwarded.TryRemove(matchId, out _);
            logger.LogWarning(ex, "No se pudo pedir el acta del partido {MatchId} al entorno que descarga", matchId);
        }
    }

    public bool IsQueued(Guid matchId) => _queued.ContainsKey(matchId);

    public bool TryDequeue(out Guid matchId) => _channel.Reader.TryRead(out matchId);

    public void Done(Guid matchId) => _queued.TryRemove(matchId, out _);

    public ValueTask<bool> WaitAsync(CancellationToken cancellationToken) => _channel.Reader.WaitToReadAsync(cancellationToken);

    public DateTimeOffset? PausedUntil { get; set; }

    // Hay actas nuevas pedidas desde la administración (ver SheetDownloads).
    public void Signal()
    {
        lock (_batchLock) _batch.TrySetResult();
    }

    public Task WhenBatch()
    {
        lock (_batchLock) return _batch.Task;
    }

    public void ResetBatchSignal()
    {
        lock (_batchLock)
            if (_batch.Task.IsCompleted) _batch = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
}
