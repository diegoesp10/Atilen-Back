using Atilen.Application.Abstractions.Alerts;
using Atilen.Application.Abstractions.OfficialSheets;
using Atilen.Application.Admin.Alerts;
using Atilen.Application.Jobs;
using Atilen.Application.Licensing;
using Atilen.Infrastructure.FootballData;
using Atilen.Infrastructure.OfficialSheets.Asturfutbol;
using Atilen.Infrastructure.Persistence;
using Atilen.Infrastructure.RealData;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Atilen.Infrastructure.Jobs;

// Cuándo toca cada trabajo en segundo plano. La hora de la última ejecución se lee de la base de datos, así que
// reiniciar la API no vuelve a lanzar los scrapeos: se espera a que pase el intervalo desde la anterior.
internal sealed class JobScheduler
{
    private static readonly TimeSpan RequestRetention = TimeSpan.FromDays(30);
    private static readonly TimeSpan RunRetention = TimeSpan.FromDays(180);

    private readonly Lock _lock = new();
    private readonly Dictionary<string, Slot> _slots;
    private readonly IServiceScopeFactory _scopes;
    private readonly IJobProgress _progress;
    private readonly IRealDataLease _lease;
    private readonly IAdminAlerts _alerts;
    private readonly string _environment;
    private readonly TimeProvider _clock;
    private readonly ILogger<JobScheduler> _logger;

    public JobScheduler(
        IOptions<FootballDataOptions> football,
        IOptions<OfficialSheetOptions> sheets,
        IOptions<LicensingOptions> licensing,
        IOptions<RealDataOptions> realData,
        IOptions<Atilen.Application.Abstractions.Videos.VideoAnalysisOptions> analysis,
        IOptions<Atilen.Infrastructure.Grounds.GroundOptions> grounds,
        IOptions<Atilen.Infrastructure.Backups.BackupOptions> backup,
        IRealDataLease lease,
        IAdminAlerts alerts,
        IHostEnvironment environment,
        IServiceScopeFactory scopes,
        IJobProgress progress,
        TimeProvider clock,
        ILogger<JobScheduler> logger)
    {
        _scopes = scopes;
        _progress = progress;
        _lease = lease;
        _alerts = alerts;
        _environment = environment.EnvironmentName;
        _clock = clock;
        _logger = logger;

        var definitions = JobCatalog.Build(football, sheets, licensing, realData, analysis, grounds, backup, lease);
        _slots = definitions.ToDictionary(d => d.Name, d => new Slot(d));
    }

    public IEnumerable<JobDefinition> Definitions => _slots.Values.Select(s => s.Definition);

    public JobDefinition Get(string job) => _slots[job].Definition;

    public (bool Running, DateTimeOffset? NextRunAt) State(string job)
    {
        var slot = _slots[job];
        lock (_lock) return (slot.Running, slot.Running ? null : slot.NextRunAt);
    }

    public JobLaunchResult Launch(string job, object? parameters = null)
    {
        if (!_slots.TryGetValue(job, out var slot)) return JobLaunchResult.NotFound;
        if (!slot.Definition.Enabled || slot.Definition.External) return JobLaunchResult.Disabled;
        if (slot.Definition.RealData && !_lease.IsHeld) return JobLaunchResult.Elsewhere;

        lock (_lock)
        {
            if (slot.Running) return JobLaunchResult.AlreadyRunning;
            slot.Triggered = true;
            slot.Manual = true;
            slot.Parameters = parameters;
            slot.Signal.TrySetResult();
        }
        return JobLaunchResult.Accepted;
    }

    // Lo pide otro trabajo, no el administrador: cuenta como automática y, si ya está en marcha, se repite en cuanto acabe
    // para recoger lo que ha llegado mientras tanto (Launch, en cambio, no hace nada si ya está en marcha).
    public void Chain(string job)
    {
        if (!_slots.TryGetValue(job, out var slot) || !slot.Definition.Enabled || slot.Definition.External) return;
        if (slot.Definition.RealData && !_lease.IsHeld) return;

        lock (_lock)
        {
            slot.Triggered = true;
            slot.Signal.TrySetResult();
        }
    }

    // Lo que se pidió al lanzarlo a mano (y se olvida al leerlo); null si fue a su hora o sin indicar nada.
    public object? TakeParameters(string job)
    {
        var slot = _slots[job];
        lock (_lock)
        {
            var parameters = slot.Parameters;
            slot.Parameters = null;
            return parameters;
        }
    }

    public Task WhenTriggered(string job)
    {
        lock (_lock) return _slots[job].Signal.Task;
    }

    public bool TryConsumeTrigger(string job) => TryConsumeTrigger(job, out _);

    // manual: lo lanzó el administrador (Launch); si no, lo pidió otro trabajo (Chain).
    public bool TryConsumeTrigger(string job, out bool manual)
    {
        var slot = _slots[job];
        lock (_lock)
        {
            manual = slot.Manual;
            if (!slot.Triggered) return false;
            slot.Triggered = false;
            slot.Manual = false;
            slot.Signal = new(TaskCreationOptions.RunContinuationsAsynchronously);
            return true;
        }
    }

    public void ScheduleNext(string job, DateTimeOffset? at)
    {
        var slot = _slots[job];
        lock (_lock) slot.NextRunAt = at;
    }

    // Primera ejecución tras arrancar: un intervalo después de la última guardada (o enseguida si nunca se ha hecho).
    // Las que quedaron en marcha porque la API se paró a medias se cierran como interrumpidas. Si la base no responde
    // (arranca a la vez, un corte de red), se reintenta con esperas crecientes: un fallo aquí saldría del trabajo y, con
    // él, pararía la API entera.
    public async Task<DateTimeOffset?> FirstDueAsync(string job, CancellationToken cancellationToken)
    {
        var wait = TimeSpan.FromSeconds(5);
        while (true)
        {
            try
            {
                return await FirstDueOnceAsync(job, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                _logger.LogWarning(ex, "{Job}: no se pudo leer la última ejecución; se reintenta en {Seconds} s", job, (int)wait.TotalSeconds);
                await Task.Delay(wait, _clock, cancellationToken);
                wait = TimeSpan.FromSeconds(Math.Min(wait.TotalSeconds * 2, 300));
            }
        }
    }

    private async Task<DateTimeOffset?> FirstDueOnceAsync(string job, CancellationToken cancellationToken)
    {
        var definition = Get(job);
        await WhenCanRunAsync(job, cancellationToken);
        var now = _clock.GetUtcNow();

        using var scope = _scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Set<JobRun>()
            .Where(r => r.Job == job && r.Status == JobRunStatus.Running)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.Status, JobRunStatus.Interrupted), cancellationToken);

        if (definition.Interval is not { } interval) return null;

        var lastStart = await db.Set<JobRun>()
            .Where(r => r.Job == job)
            .OrderByDescending(r => r.StartedAt)
            .Select(r => (DateTimeOffset?)r.StartedAt)
            .FirstOrDefaultAsync(cancellationToken);

        var earliest = now + definition.FirstRunDelay;
        if (definition.RunAtStartup) return earliest;
        // A día fijo: el siguiente tras la última ejecución; si se pasó con la API apagada, se hace al arrancar.
        if (definition.Weekly is { } weekly)
        {
            var next = weekly.Next(lastStart ?? now);
            return next > earliest ? next : earliest;
        }
        if (lastStart is null) return earliest;
        var due = lastStart.Value + interval;
        return due > earliest ? due : earliest;
    }

    // Las descargas de datos reales esperan a que este proceso tenga el bloqueo (si otro entorno está descargando, hasta que
    // pare); los demás trabajos, nada.
    public Task WhenCanRunAsync(string job, CancellationToken cancellationToken) =>
        Get(job).RealData ? _lease.WhenHeldAsync(cancellationToken) : Task.CompletedTask;

    // Espera a la hora prevista, a que se lance a mano desde /jobs o a que lo pida otro trabajo (Chain); devuelve si ha sido
    // a mano.
    public async Task<bool> WaitAsync(string job, DateTimeOffset? due, CancellationToken cancellationToken)
    {
        ScheduleNext(job, due);
        while (true)
        {
            if (TryConsumeTrigger(job, out var manual)) return manual;

            var signal = WhenTriggered(job);
            if (due is null)
            {
                await signal.WaitAsync(cancellationToken);
                continue;
            }

            var wait = due.Value - _clock.GetUtcNow();
            if (wait <= TimeSpan.Zero) return false;

            using var delay = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            await Task.WhenAny(signal, Task.Delay(WallClockDelay.Step(wait), _clock, delay.Token));
            await delay.CancelAsync();
            cancellationToken.ThrowIfCancellationRequested();
        }
    }

    public async Task RunAsync(
        string job, bool manual, Func<CancellationToken, Task<JobOutcome>> work, CancellationToken cancellationToken, JobScope? scope = null)
    {
        var slot = _slots[job];
        if (slot.Definition.RealData && !_lease.IsHeld)
        {
            _logger.LogInformation("{Job}: no se ejecuta, los datos reales los descarga otro entorno", job);
            return;
        }

        lock (_lock) slot.Running = true;
        _progress.Start(job);

        var run = new JobRun
        {
            Id = Guid.CreateVersion7(),
            Job = job,
            Manual = manual,
            Status = JobRunStatus.Running,
            StartedAt = _clock.GetUtcNow(),
            ScopeKind = scope?.Kind,
            ScopeLabel = scope?.Label,
            Environment = _environment,
        };

        var status = JobRunStatus.Succeeded;
        string? summary = null;
        IReadOnlyList<string> errors = [];
        var quiet = false;
        var leaseLost = slot.Definition.RealData ? _lease.HeldToken : CancellationToken.None;
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, leaseLost);
        try
        {
            await SaveAsync(db => db.Add(run));
            JobContext.RunId = run.Id;

            var outcome = await work(linked.Token);
            summary = outcome.Summary;
            errors = outcome.Errors;
            status = errors.Count == 0 ? JobRunStatus.Succeeded : JobRunStatus.Partial;
            quiet = outcome.Quiet && errors.Count == 0;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            status = JobRunStatus.Interrupted;
            summary = "Parada al apagar la API";
            throw;
        }
        catch (OperationCanceledException) when (leaseLost.IsCancellationRequested)
        {
            status = JobRunStatus.Interrupted;
            summary = "Parada: este entorno ha perdido el bloqueo de los datos reales y puede descargarlos otro";
        }
        catch (ProviderThrottledException ex)
        {
            status = JobRunStatus.Paused;
            summary = ex.Message;
            throw;
        }
        catch (Exception ex)
        {
            status = JobRunStatus.Failed;
            errors = [ex.Message];
            throw;
        }
        finally
        {
            JobContext.RunId = null;
            // Primero se guarda el resultado: si no, durante un instante el trabajo ya no figura en marcha pero su
            // última ejecución sí.
            await FinishAsync(run.Id, status, summary, errors, quiet);
            lock (_lock) slot.Running = false;
            _progress.Finish(job);
            await AlertAsync(slot.Definition, status, errors);

            // Lo que acaba de bajar a la base de datos reales llega enseguida a la de este entorno.
            if (slot.Definition.RealData) Launch(JobNames.RealDataCopy);
        }
    }

    // El administrador se entera por correo de lo que falla (uno al día por trabajo como mucho) y lo que vuelve a ir bien
    // rearma el aviso. Una pausa por la federación o una parada no son fallos.
    private Task AlertAsync(JobDefinition job, string status, IReadOnlyList<string> errors) => status switch
    {
        JobRunStatus.Succeeded => _alerts.ResolveAsync(AdminAlertCatalog.JobKey(job.Name), CancellationToken.None),
        JobRunStatus.Failed or JobRunStatus.Partial => _alerts.RaiseAsync(AdminAlertCatalog.JobFailed(job.Name, job.Title, status, errors), CancellationToken.None),
        _ => Task.CompletedTask,
    };

    // Cada ejecución se cierra en la base de su trabajo: las descargas en la de los datos reales (junto con su registro de
    // llamadas), los demás en la del entorno.
    private async Task FinishAsync(Guid runId, string status, string? summary, IReadOnlyList<string> errors, bool quiet)
    {
        try
        {
            using var scope = _scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var now = _clock.GetUtcNow();

            var run = await db.Set<JobRun>().SingleOrDefaultAsync(r => r.Id == runId);
            if (run is not null && quiet)
            {
                db.Remove(run);
                await db.SaveChangesAsync();
            }
            else if (run is not null)
            {
                run.Status = status;
                run.FinishedAt = now;
                run.Summary = summary is { Length: > 1000 } ? summary[..1000] : summary;
                run.Errors = errors.Count == 0 ? null : string.Join('\n', errors);
                run.Requests = RealDataAmbient.Active ? await db.Set<ScrapeRequest>().CountAsync(r => r.JobRunId == runId) : 0;
                await db.SaveChangesAsync();
            }

            var runCutoff = now - RunRetention;
            await db.Set<JobRun>().Where(r => r.StartedAt < runCutoff).ExecuteDeleteAsync();
            if (RealDataAmbient.Active)
            {
                var requestCutoff = now - RequestRetention;
                await db.Set<ScrapeRequest>().Where(r => r.At < requestCutoff).ExecuteDeleteAsync();
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "No se pudo guardar el final de la ejecución {RunId}", runId);
        }
    }

    private async Task SaveAsync(Action<AppDbContext> change)
    {
        using var scope = _scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        change(db);
        await db.SaveChangesAsync();
    }

    private sealed class Slot(JobDefinition definition)
    {
        public JobDefinition Definition { get; } = definition;
        public bool Running;
        public bool Triggered;
        public bool Manual;
        public object? Parameters;
        public DateTimeOffset? NextRunAt;
        public TaskCompletionSource Signal = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
}
