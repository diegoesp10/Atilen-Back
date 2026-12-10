using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Jobs;
using Atilen.Application.Privacy.Retention;
using Atilen.Infrastructure.Jobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Atilen.Infrastructure.Privacy;

// Una vez al día borra lo que ha cumplido su plazo de conservación (no llama a nada de fuera).
internal sealed class DataRetentionWorker(
    IServiceScopeFactory scopeFactory,
    JobScheduler scheduler,
    TimeProvider clock,
    ILogger<DataRetentionWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var job = scheduler.Get(JobNames.DataRetention);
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
                    logger.LogError(ex, "Error aplicando los plazos de conservación");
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
        var handler = scope.ServiceProvider.GetRequiredService<ICommandHandler<ApplyDataRetentionCommand, DataRetentionApplied>>();
        var result = await handler.Handle(new ApplyDataRetentionCommand(), cancellationToken);
        return new JobOutcome(DataRetentionSummary.Of(result), []);
    }
}

internal static class DataRetentionSummary
{
    public static string Of(DataRetentionApplied result) =>
        result.AuditEntriesPurged switch
        {
            0 => "Nada caducado",
            1 => "1 entrada del registro de actividad caducada, borrada",
            var n => $"{n} entradas del registro de actividad caducadas, borradas",
        };
}
