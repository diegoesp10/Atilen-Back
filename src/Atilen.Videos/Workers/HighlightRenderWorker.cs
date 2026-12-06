using Microsoft.Extensions.Options;
using Atilen.Application.Abstractions.Videos;
using Atilen.Application.Highlights;
using Atilen.Domain.Highlights;

namespace Atilen.Videos.Workers;

// Recorta las jugadas destacadas de una en una, en cuanto se guarda una (señal) o, si no, cada PollSeconds. Va aparte del
// compresor: una jugada de 20 segundos no espera a que termine de comprimirse un partido entero. Al arrancar devuelve a la
// cola lo que se quedó a medias; cada hora borra los recortes que ya no tiene nadie.
internal sealed class HighlightRenderWorker(
    IServiceScopeFactory scopes,
    IHighlightRenderSignal signal,
    IOptions<HighlightOptions> options,
    ILogger<HighlightRenderWorker> logger) : BackgroundService
{
    private static readonly TimeSpan StartDelay = TimeSpan.FromSeconds(8);
    private static readonly TimeSpan PurgeEvery = TimeSpan.FromHours(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Delay(StartDelay, stoppingToken);

        using (var scope = scopes.CreateScope())
        {
            if (!scope.ServiceProvider.GetRequiredService<HighlightRenderer>().IsAvailable)
            {
                logger.LogWarning("Sin ffmpeg (VideoProcessing:FfmpegPath): las jugadas destacadas se quedan en cola hasta que esté instalado");
                return;
            }
        }

        await RecoverAsync(stoppingToken);

        var poll = TimeSpan.FromSeconds(Math.Max(5, options.Value.PollSeconds));
        var nextPurge = DateTimeOffset.UtcNow;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (await RenderOneAsync(stoppingToken)) continue;

                if (DateTimeOffset.UtcNow >= nextPurge)
                {
                    nextPurge = DateTimeOffset.UtcNow + PurgeEvery;
                    await PurgeAsync(stoppingToken);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "El recortador de jugadas falló; se vuelve a intentar en {Seconds} s", poll.TotalSeconds);
            }

            await signal.WaitAsync(poll, stoppingToken);
        }
    }

    private async Task RecoverAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var scope = scopes.CreateScope();
            var requeued = await scope.ServiceProvider.GetRequiredService<HighlightRenderer>().RequeueInterruptedAsync(cancellationToken);
            if (requeued > 0)
                logger.LogInformation("Jugadas a medias en la parada anterior: {Requeued} vuelven a la cola", requeued);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "No se pudieron revisar las jugadas a medias; se sigue con la cola");
        }
    }

    // true si había alguna que recortar.
    private async Task<bool> RenderOneAsync(CancellationToken stoppingToken)
    {
        using var scope = scopes.CreateScope();
        var renderer = scope.ServiceProvider.GetRequiredService<HighlightRenderer>();
        HighlightClip? clip = await renderer.ClaimNextAsync(stoppingToken);
        if (clip is null) return false;

        await renderer.RenderAsync(clip, stoppingToken);
        return true;
    }

    private async Task PurgeAsync(CancellationToken stoppingToken)
    {
        using var scope = scopes.CreateScope();
        var purged = await scope.ServiceProvider.GetRequiredService<HighlightRenderer>().PurgeUnusedAsync(stoppingToken);
        if (purged > 0)
            logger.LogInformation("Recortes de jugadas que ya no tenía nadie: {Purged} borrados", purged);
    }
}
