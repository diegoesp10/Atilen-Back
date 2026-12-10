using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Jobs;
using Atilen.Application.Privacy.Deletion;
using Atilen.Application.Privacy.Retention;
using Atilen.Infrastructure.Jobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Atilen.Infrastructure.Privacy;

// Una vez al día borra lo que ha cumplido su plazo de conservación y cumple las bajas vencidas (solo manda correos).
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

    // Primero lo caducado del registro y luego las bajas que han cumplido sus 30 días, cada una en su propio ámbito (su
    // contexto y su transacción): si una falla, queda pendiente para la próxima vuelta y las demás siguen.
    private async Task<JobOutcome> RunOnceAsync(CancellationToken cancellationToken)
    {
        DataRetentionApplied retention;
        IReadOnlyList<Guid> due;
        using (var scope = scopeFactory.CreateScope())
        {
            var handler = scope.ServiceProvider.GetRequiredService<ICommandHandler<ApplyDataRetentionCommand, DataRetentionApplied>>();
            retention = await handler.Handle(new ApplyDataRetentionCommand(), cancellationToken);
            var list = scope.ServiceProvider.GetRequiredService<IQueryHandler<ListDueAccountDeletionsQuery, IReadOnlyList<Guid>>>();
            due = await list.Handle(new ListDueAccountDeletionsQuery(DeletionsPerRun), cancellationToken);
        }

        var deleted = 0;
        var errors = new List<string>();
        foreach (var deletionId in due)
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var handler = scope.ServiceProvider.GetRequiredService<ICommandHandler<CompleteAccountDeletionCommand, bool>>();
                if (await handler.Handle(new CompleteAccountDeletionCommand(deletionId), cancellationToken)) deleted++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Error cumpliendo la baja {DeletionId}", deletionId);
                errors.Add($"Baja {deletionId}: {ex.Message}");
            }
        }

        return new JobOutcome(DataRetentionSummary.Of(retention.AuditEntriesPurged, deleted), errors);
    }

    // Las bajas de un día caben de sobra; si alguna vez hay más, siguen en la próxima vuelta.
    private const int DeletionsPerRun = 200;
}

internal static class DataRetentionSummary
{
    public static string Of(int auditEntriesPurged, int accountsDeleted)
    {
        var parts = new List<string>();
        if (auditEntriesPurged > 0)
            parts.Add(auditEntriesPurged == 1 ? "1 entrada del registro de actividad caducada, borrada" : $"{auditEntriesPurged} entradas del registro de actividad caducadas, borradas");
        if (accountsDeleted > 0)
            parts.Add(accountsDeleted == 1 ? "1 cuenta borrada al cumplirse su baja" : $"{accountsDeleted} cuentas borradas al cumplirse su baja");
        return parts.Count == 0 ? "Nada caducado" : string.Join("; ", parts);
    }
}
