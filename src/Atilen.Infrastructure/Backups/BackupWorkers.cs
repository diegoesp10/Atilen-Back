using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Backups;
using Atilen.Application.Jobs;
using Atilen.Infrastructure.Jobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Atilen.Infrastructure.Backups;

// Cada pocas horas (Backup:IntervalHours), una copia. Si falla se reintenta a la hora, sin esperar a la siguiente.
internal sealed class BackupWorker(
    IServiceProvider services, JobScheduler scheduler, BackupAlerts alerts, IJobProgress progress, TimeProvider clock, ILogger<BackupWorker> logger)
    : BackupJobWorker(JobNames.Backup, BackupFailureKind.Backup, scheduler, alerts, progress, clock, logger)
{
    private static readonly TimeSpan RetryAfterFailure = TimeSpan.FromHours(1);

    protected override Task<BackupReport> WorkAsync(Action<string> step, CancellationToken cancellationToken) =>
        services.GetRequiredService<BackupRunner>().RunAsync(step, cancellationToken);

    protected override DateTimeOffset? NextDue(JobDefinition job, DateTimeOffset now, bool failed) =>
        job.Interval is { } interval ? now + (failed && interval > RetryAfterFailure ? RetryAfterFailure : interval) : null;
}

// Cada semana (Backup:RestoreTest), la prueba de que la última copia se puede restaurar.
internal sealed class BackupRestoreTestWorker(
    IServiceProvider services, JobScheduler scheduler, BackupAlerts alerts, IJobProgress progress, TimeProvider clock, ILogger<BackupRestoreTestWorker> logger)
    : BackupJobWorker(JobNames.BackupRestoreTest, BackupFailureKind.RestoreTest, scheduler, alerts, progress, clock, logger)
{
    protected override Task<BackupReport> WorkAsync(Action<string> step, CancellationToken cancellationToken) =>
        services.GetRequiredService<BackupRestorer>().TestAsync(step, cancellationToken);

    protected override DateTimeOffset? NextDue(JobDefinition job, DateTimeOffset now, bool failed) => job.Weekly?.Next(now);
}

// El bucle de los dos trabajos de copias: esperar a su hora (o a que se lancen desde /jobs), ejecutar, y avisar por correo
// si fallan. Lo que van haciendo se ve en directo en /jobs.
internal abstract class BackupJobWorker(
    string jobName,
    BackupFailureKind kind,
    JobScheduler scheduler,
    BackupAlerts alerts,
    IJobProgress progress,
    TimeProvider clock,
    ILogger logger) : BackgroundService
{
    protected abstract Task<BackupReport> WorkAsync(Action<string> step, CancellationToken cancellationToken);

    protected abstract DateTimeOffset? NextDue(JobDefinition job, DateTimeOffset now, bool failed);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var job = scheduler.Get(jobName);
        if (!job.Enabled) return;
        try
        {
            var due = await scheduler.FirstDueAsync(job.Name, stoppingToken);
            while (!stoppingToken.IsCancellationRequested)
            {
                var manual = await scheduler.WaitAsync(job.Name, due, stoppingToken);
                var failed = false;
                try
                {
                    await scheduler.RunAsync(job.Name, manual, RunOnceAsync, stoppingToken);
                    alerts.Succeeded(kind);
                }
                catch (Exception ex) when (ex is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
                {
                    failed = true;
                    logger.LogError(ex, "Ha fallado el trabajo {Job}", job.Name);
                    await alerts.FailedAsync(kind, ex.Message, stoppingToken);
                }

                due = NextDue(job, clock.GetUtcNow(), failed);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Apagado ordenado.
        }
    }

    private async Task<JobOutcome> RunOnceAsync(CancellationToken cancellationToken)
    {
        var report = await WorkAsync(text => progress.Event(jobName, text), cancellationToken);
        return new JobOutcome(report.Summary, report.Warnings);
    }
}

// El correo al administrador (Backup:AlertEmail) cuando falla una copia o su prueba: el primer fallo tras uno correcto
// avisa en el momento y, mientras siga fallando, uno al día como mucho (no uno por intento).
internal sealed class BackupAlerts(
    IServiceScopeFactory scopes, IOptions<BackupOptions> options, TimeProvider clock, ILogger<BackupAlerts> logger)
{
    private static readonly TimeSpan Silence = TimeSpan.FromHours(24);

    private readonly Lock _lock = new();
    private readonly Dictionary<BackupFailureKind, DateTimeOffset> _lastSent = [];

    public void Succeeded(BackupFailureKind kind)
    {
        lock (_lock) _lastSent.Remove(kind);
    }

    public async Task FailedAsync(BackupFailureKind kind, string error, CancellationToken cancellationToken)
    {
        var to = options.Value.AlertEmail;
        if (string.IsNullOrWhiteSpace(to)) return;
        var now = clock.GetUtcNow();
        lock (_lock)
        {
            if (_lastSent.TryGetValue(kind, out var last) && now - last < Silence) return;
            _lastSent[kind] = now;
        }

        try
        {
            using var scope = scopes.CreateScope();
            var handler = scope.ServiceProvider.GetRequiredService<ICommandHandler<NotifyBackupFailureCommand, bool>>();
            if (!await handler.Handle(new NotifyBackupFailureCommand(to, kind, now, [error]), cancellationToken))
                logger.LogWarning("No se ha podido avisar por correo del fallo de las copias (el correo no está configurado)");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "No se ha podido avisar por correo del fallo de las copias");
        }
    }
}
