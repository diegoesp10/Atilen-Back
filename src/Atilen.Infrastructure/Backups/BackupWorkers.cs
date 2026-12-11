using Atilen.Application.Jobs;
using Atilen.Infrastructure.Jobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Atilen.Infrastructure.Backups;

// Cada pocas horas (Backup:IntervalHours), una copia. Si falla se reintenta a la hora, sin esperar a la siguiente.
internal sealed class BackupWorker(
    IServiceProvider services, JobScheduler scheduler, IJobProgress progress, TimeProvider clock, ILogger<BackupWorker> logger)
    : BackupJobWorker(JobNames.Backup, scheduler, progress, clock, logger)
{
    private static readonly TimeSpan RetryAfterFailure = TimeSpan.FromHours(1);

    protected override Task<BackupReport> WorkAsync(Action<string> step, CancellationToken cancellationToken) =>
        services.GetRequiredService<BackupRunner>().RunAsync(step, cancellationToken);

    protected override DateTimeOffset? NextDue(JobDefinition job, DateTimeOffset now, bool failed) =>
        job.Interval is { } interval ? now + (failed && interval > RetryAfterFailure ? RetryAfterFailure : interval) : null;
}

// Cada semana (Backup:RestoreTest), la prueba de que la última copia se puede restaurar.
internal sealed class BackupRestoreTestWorker(
    IServiceProvider services, JobScheduler scheduler, IJobProgress progress, TimeProvider clock, ILogger<BackupRestoreTestWorker> logger)
    : BackupJobWorker(JobNames.BackupRestoreTest, scheduler, progress, clock, logger)
{
    protected override Task<BackupReport> WorkAsync(Action<string> step, CancellationToken cancellationToken) =>
        services.GetRequiredService<BackupRestorer>().TestAsync(step, cancellationToken);

    protected override DateTimeOffset? NextDue(JobDefinition job, DateTimeOffset now, bool failed) => job.Weekly?.Next(now);
}

// El bucle de los dos trabajos de copias: esperar a su hora (o a que se lancen desde /jobs) y ejecutar; si fallan, el
// planificador avisa al administrador por correo (Alerts:Email). Lo que van haciendo se ve en directo en /jobs.
internal abstract class BackupJobWorker(
    string jobName,
    JobScheduler scheduler,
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
                }
                catch (Exception ex) when (ex is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
                {
                    failed = true;
                    logger.LogError(ex, "Ha fallado el trabajo {Job}", job.Name);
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
