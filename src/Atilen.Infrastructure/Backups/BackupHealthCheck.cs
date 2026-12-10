using Atilen.Application.Jobs;
using Atilen.Infrastructure.Jobs;
using Atilen.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

namespace Atilen.Infrastructure.Backups;

// /api/health dice «Degraded» (sin dejar de responder 200: el contenedor sigue sano) si las copias no van al día: ninguna
// correcta en dos intervalos y una hora, o la prueba de restauración falló, lleva más de ocho días sin hacerse o no se ha
// hecho nunca con copias de hace más de ocho días. El detalle, en /jobs.
internal sealed class BackupHealthCheck(AppDbContext db, IOptions<BackupOptions> options, TimeProvider clock) : IHealthCheck
{
    internal static readonly TimeSpan TestAge = TimeSpan.FromDays(8);

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var settings = options.Value;
        var runs = db.Set<JobRun>().AsNoTracking();
        var backups = runs.Where(r => r.Job == JobNames.Backup && (r.Status == JobRunStatus.Succeeded || r.Status == JobRunStatus.Partial));
        var firstBackup = await backups.MinAsync(r => (DateTimeOffset?)r.StartedAt, cancellationToken);
        var lastBackup = firstBackup is null ? null : await backups.MaxAsync(r => (DateTimeOffset?)r.StartedAt, cancellationToken);
        var lastTest = settings.RestoreTest.Enabled
            ? await runs
                .Where(r => r.Job == JobNames.BackupRestoreTest && r.Status != JobRunStatus.Running)
                .OrderByDescending(r => r.StartedAt)
                .Select(r => new BackupTestRun(r.StartedAt, r.Status == JobRunStatus.Failed))
                .FirstOrDefaultAsync(cancellationToken)
            : null;

        var problems = Problems(new BackupHistory(firstBackup, lastBackup, lastTest), settings.Interval, settings.RestoreTest.Enabled, clock.GetUtcNow());
        return problems.Count == 0
            ? HealthCheckResult.Healthy("Copias de seguridad al día")
            : HealthCheckResult.Degraded($"Copias de seguridad: {string.Join("; ", problems)}");
    }

    internal static List<string> Problems(BackupHistory history, TimeSpan interval, bool testEnabled, DateTimeOffset now)
    {
        var problems = new List<string>();
        if (history.LastBackup is not { } lastBackup) problems.Add("todavía no hay ninguna copia correcta");
        else if (now - lastBackup > interval * 2 + TimeSpan.FromHours(1))
            problems.Add($"la última copia correcta es de hace {(int)(now - lastBackup).TotalHours} h");

        if (!testEnabled) return problems;
        if (history.LastTest is { Failed: true }) problems.Add("la última prueba de restauración falló");
        else if (history.LastTest is { } test && now - test.At > TestAge)
            problems.Add($"la última prueba de restauración es de hace {(int)(now - test.At).TotalDays} días");
        else if (history.LastTest is null && history.FirstBackup is { } first && now - first > TestAge)
            problems.Add("nunca se ha probado a restaurar una copia");
        return problems;
    }
}

internal sealed record BackupTestRun(DateTimeOffset At, bool Failed);

internal sealed record BackupHistory(DateTimeOffset? FirstBackup, DateTimeOffset? LastBackup, BackupTestRun? LastTest);
