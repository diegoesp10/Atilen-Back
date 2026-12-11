using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Jobs;
using Atilen.Application.OfficialSheets;
using Atilen.Infrastructure.Jobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Atilen.Infrastructure.OfficialSheets;

// Avisos de las actas oficiales recién llegadas a los dos equipos de cada partido (no llama a nada de fuera): a su hora y
// en cuanto una copia de los datos reales trae actas nuevas.
internal sealed class OfficialSheetAlertsWorker(
    IServiceScopeFactory scopeFactory,
    JobScheduler scheduler,
    TimeProvider clock,
    ILogger<OfficialSheetAlertsWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var job = scheduler.Get(JobNames.OfficialSheetAlerts);
        if (!job.Enabled) return;
        try
        {
            var due = await scheduler.FirstDueAsync(job.Name, stoppingToken);
            while (!stoppingToken.IsCancellationRequested)
            {
                var manual = await scheduler.WaitAsync(job.Name, due, stoppingToken);
                try
                {
                    await scheduler.RunAsync(job.Name, manual, RunOnceAsync, stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
                {
                    logger.LogError(ex, "Error creando los avisos de las actas oficiales");
                }

                due = job.Interval is { } interval ? clock.GetUtcNow() + interval : null;
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Apagado ordenado.
        }
    }

    private async Task<JobOutcome> RunOnceAsync(CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();
        var handler = scope.ServiceProvider.GetRequiredService<ICommandHandler<SyncOfficialSheetAlertsCommand, OfficialSheetAlertsSynced>>();
        var result = await handler.Handle(new SyncOfficialSheetAlertsCommand(), cancellationToken);
        if (result.Raised == 0)
            return new JobOutcome("Ningún acta nueva que avisar", [], Quiet: true);

        var matches = result.Matches == 1 ? "1 partido" : $"{result.Matches} partidos";
        var alerts = result.Raised == 1 ? "1 aviso" : $"{result.Raised} avisos";
        return new JobOutcome($"Acta oficial de {matches} avisada a sus equipos ({alerts})", []);
    }
}
