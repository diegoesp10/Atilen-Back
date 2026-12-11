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

    // Primero las bajas que han cumplido sus 30 días y las plantillas que llevan un año cerradas, cada una en su propio
    // ámbito (su contexto y su transacción): si una falla, queda pendiente para la próxima vuelta y las demás siguen. Después,
    // de golpe, lo demás que ha caducado (con las plantillas ya borradas, también los nombramientos que usaban).
    private async Task<JobOutcome> RunOnceAsync(CancellationToken cancellationToken)
    {
        var errors = new List<string>();
        var deleted = await RunEachAsync(
            new ListDueAccountDeletionsQuery(PerRun), id => new CompleteAccountDeletionCommand(id), "Baja", errors, cancellationToken);
        var purged = await RunEachAsync(
            new ListExpiredClosedSquadsQuery(PerRun), id => new PurgeClosedSquadCommand(id), "Plantilla", errors, cancellationToken);

        DataRetentionApplied retention;
        using (var scope = scopeFactory.CreateScope())
        {
            var handler = scope.ServiceProvider.GetRequiredService<ICommandHandler<ApplyDataRetentionCommand, DataRetentionApplied>>();
            retention = await handler.Handle(new ApplyDataRetentionCommand(), cancellationToken);
        }

        return new JobOutcome(DataRetentionSummary.Of(retention, deleted, purged), errors);
    }

    private async Task<int> RunEachAsync<TQuery, TCommand>(
        TQuery list, Func<Guid, TCommand> commandFor, string label, List<string> errors, CancellationToken cancellationToken)
        where TQuery : IQuery<IReadOnlyList<Guid>>
        where TCommand : ICommand<bool>
    {
        IReadOnlyList<Guid> ids;
        using (var scope = scopeFactory.CreateScope())
            ids = await scope.ServiceProvider.GetRequiredService<IQueryHandler<TQuery, IReadOnlyList<Guid>>>().Handle(list, cancellationToken);

        var done = 0;
        foreach (var id in ids)
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var handler = scope.ServiceProvider.GetRequiredService<ICommandHandler<TCommand, bool>>();
                if (await handler.Handle(commandFor(id), cancellationToken)) done++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Error en {Label} {Id} al aplicar los plazos", label, id);
                errors.Add($"{label} {id}: {ex.Message}");
            }
        }
        return done;
    }

    // Las bajas y las plantillas de un día caben de sobra; si alguna vez hay más, siguen en la próxima vuelta.
    private const int PerRun = 200;
}

internal static class DataRetentionSummary
{
    public static string Of(DataRetentionApplied retention, int accountsDeleted, int squadsPurged)
    {
        var parts = new List<string>();
        Add(parts, accountsDeleted, "cuenta borrada al cumplirse su baja", "cuentas borradas al cumplirse su baja");
        Add(parts, squadsPurged, "plantilla de un club cerrado hace un año, borrada", "plantillas de clubes cerrados hace un año, borradas");
        Add(parts, retention.ClosedClubRecords, "taquilla, partido o nombramiento de un club cerrado, borrado",
            "taquillas, partidos y nombramientos de clubes cerrados, borrados");
        Add(parts, retention.AuditEntries, "entrada del registro de actividad caducada, borrada",
            "entradas del registro de actividad caducadas, borradas");
        Add(parts, retention.DeletionProofs, "constancia de una baja caducada, borrada", "constancias de bajas caducadas, borradas");
        Add(parts, retention.CookieConsents, "elección de cookies caducada, borrada", "elecciones de cookies caducadas, borradas");
        Add(parts, retention.PaymentRecords, "dato de compras o cobros de una cuenta borrada, eliminado", "datos de compras y cobros de cuentas borradas, eliminados");
        Add(parts, retention.PilotRequests, "solicitud de piloto caducada, borrada", "solicitudes de piloto caducadas, borradas");
        return parts.Count == 0 ? "Nada caducado" : string.Join("; ", parts);
    }

    private static void Add(List<string> parts, int count, string one, string many)
    {
        if (count > 0) parts.Add(count == 1 ? $"1 {one}" : $"{count} {many}");
    }
}
