using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Jobs;
using Atilen.Application.Stats.PreviewAccuracy;
using Atilen.Infrastructure.Jobs;

namespace Atilen.Infrastructure.Stats;

// Aciertos de la previa: la previa de cada partido jugado frente a cómo acabó, guardada partido a partido (no llama a nada
// de fuera). Lo despierta la copia de los datos reales en cuanto trae resultados (JobScheduler.Chain), el arranque de la API
// y el administrador; su intervalo es solo por si acaso.
internal sealed class PreviewAccuracyWorker(
    IServiceScopeFactory scopeFactory,
    JobScheduler scheduler,
    TimeProvider clock,
    ILogger<PreviewAccuracyWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var job = scheduler.Get(JobNames.PreviewAccuracy);
        if (!job.Enabled) return;
        try
        {
            var due = await scheduler.FirstDueAsync(job.Name, stoppingToken);
            while (!stoppingToken.IsCancellationRequested)
            {
                var manual = await scheduler.WaitAsync(job.Name, due, stoppingToken);
                try
                {
                    await scheduler.RunAsync(job.Name, manual, ct => RunOnceAsync(manual, ct), stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
                {
                    logger.LogError(ex, "Error calculando los aciertos de la previa");
                }

                due = job.Interval is { } interval ? clock.GetUtcNow() + interval : null;
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Apagado ordenado.
        }
    }

    // Sin cambios no se guarda en el historial, salvo si lo ha lanzado el administrador: así ve que está al día.
    private async Task<JobOutcome> RunOnceAsync(bool manual, CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();
        var handler = scope.ServiceProvider.GetRequiredService<ICommandHandler<RefreshPreviewAccuracyCommand, PreviewAccuracyRefreshed>>();
        var result = await handler.Handle(new RefreshPreviewAccuracyCommand(), cancellationToken);
        return new JobOutcome(result.Describe(), [], Quiet: !result.AnyChange && !manual);
    }
}
