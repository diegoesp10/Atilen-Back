using Atilen.Application.Videos.Analysis;
using Atilen.Domain.Videos;

namespace Atilen.Application.Tests.VideoAnalysis;

// La concesión del análisis al trabajador: latidos, cortes de red, apagados y concesiones caducadas.
public class AnalysisLeaseTests
{
    [Fact]
    public async Task A_worker_shutting_down_mid_analysis_puts_it_back_in_the_queue_without_spending_an_attempt()
    {
        var world = new AnalysisWorld();
        await world.Queue.EnqueueAsync(world.ReadyVideo(), default);
        var job = (await world.Processor.ClaimAsync(world.Caller, default))!;
        var analysis = world.Analyses.Items.Single();

        Assert.True((await world.Processor.ReleaseAsync(world.Caller, job.AnalysisId, new AnalyzerRelease(job.JobRunId), default)).Accepted);

        Assert.Equal((VideoAnalysisStatus.Pending, 0, null), (analysis.Status, analysis.Attempts, analysis.WorkerId));
        Assert.False(world.Jobs.Finished!.Value.Succeeded);
        Assert.Contains("interrumpido", world.Jobs.Finished!.Value.Summary);
        Assert.Equal(analysis.Id, (await world.Processor.ClaimAsync(world.Other, default))!.AnalysisId);
    }

    [Fact]
    public async Task A_fresh_heartbeat_takes_back_what_a_dead_process_of_the_same_worker_left_and_leaves_live_ones_alone()
    {
        var world = new AnalysisWorld();
        await world.Queue.EnqueueAsync(world.ReadyVideo(), default);
        await world.Processor.ClaimAsync(world.Caller, default);
        var analysis = world.Analyses.Items.Single();
        var restarted = new AnalyzerCaller("local", "EQUIPO-GPU:5151");

        // Otro trabajador que arranca, o el mismo equipo sin ser su primer latido: lo que está vivo no se toca.
        world.Clock.Advance(TimeSpan.FromMinutes(5));
        Assert.Equal(0, (await world.Processor.HeartbeatAsync(world.Other, new AnalyzerHeartbeatRequest(world.Clock.GetUtcNow(), Fresh: true), default)).Recovered);
        Assert.Equal(0, (await world.Processor.HeartbeatAsync(restarted, new AnalyzerHeartbeatRequest(world.Clock.GetUtcNow()), default)).Recovered);
        Assert.Equal(VideoAnalysisStatus.Running, analysis.Status);

        // Al arrancar otra vez en ese equipo, lo del proceso anterior (que ya no existe) vuelve a la cola sin esperar a que caduque.
        Assert.Equal(1, (await world.Processor.HeartbeatAsync(restarted, new AnalyzerHeartbeatRequest(world.Clock.GetUtcNow(), Fresh: true), default)).Recovered);
        Assert.Equal((VideoAnalysisStatus.Pending, 1, null), (analysis.Status, analysis.Attempts, analysis.WorkerId));
        Assert.Contains("se paró a medias", analysis.Error);
        Assert.Equal(world.Clock.GetUtcNow(), world.Heartbeats.LastSeen);
    }

    [Fact]
    public async Task A_lease_without_reports_expires_and_after_the_last_attempt_the_analysis_fails()
    {
        var world = new AnalysisWorld();
        await world.Queue.EnqueueAsync(world.ReadyVideo(), default);
        await world.Processor.ClaimAsync(world.Caller, default);
        var analysis = world.Analyses.Items.Single();

        // Más de 10 min sin avisos (Analysis:LeaseMinutes): el siguiente latido de cualquiera lo devuelve a la cola.
        world.Clock.Advance(TimeSpan.FromMinutes(11));
        Assert.Equal(1, (await world.Processor.HeartbeatAsync(world.Other, new AnalyzerHeartbeatRequest(world.Clock.GetUtcNow()), default)).Recovered);
        Assert.Equal(VideoAnalysisStatus.Pending, analysis.Status);

        // Segundo intento (MaxAttempts = 2) y vuelve a morir: ya no se reintenta.
        Assert.Equal(analysis.Id, (await world.Processor.ClaimAsync(world.Other, default))!.AnalysisId);
        world.Clock.Advance(TimeSpan.FromMinutes(11));
        Assert.Null(await world.Processor.ClaimAsync(world.Caller, default));
        Assert.Equal((VideoAnalysisStatus.Failed, 2), (analysis.Status, analysis.Attempts));
    }

    [Fact]
    public async Task A_worker_back_from_a_network_cut_keeps_its_own_analysis()
    {
        var world = new AnalysisWorld();
        await world.Queue.EnqueueAsync(world.ReadyVideo(), default);
        var job = (await world.Processor.ClaimAsync(world.Caller, default))!;
        var analysis = world.Analyses.Items.Single();

        // Un cuarto de hora sin conexión: el alquiler caducó, pero vuelve el mismo proceso y nadie se lo ha quitado.
        world.Clock.Advance(TimeSpan.FromMinutes(15));
        Assert.Equal(0, (await world.Processor.HeartbeatAsync(world.Caller, new AnalyzerHeartbeatRequest(AnalysisWorld.Start), default)).Recovered);
        Assert.Equal(job.AnalysisId, (await world.Processor.ClaimAsync(world.Caller, default))!.AnalysisId);
        Assert.Equal(AnalyzerCommand.Continue, await world.Processor.ReportAsync(world.Caller, job.AnalysisId, new AnalyzerReport(60), default));

        Assert.Equal((VideoAnalysisStatus.Running, 1, (DateTimeOffset?)world.Clock.GetUtcNow()), (analysis.Status, analysis.Attempts, analysis.HeartbeatAt));
    }
}
