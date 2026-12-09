using Atilen.Application.Videos.Analysis;
using Atilen.Domain.Videos;

namespace Atilen.Application.Tests.VideoAnalysis;

// Los análisis en pausa: no se reparten, sobreviven a la caída del trabajador y el tiempo en pausa no cuenta.
public class AnalysisPauseTests
{
    [Fact]
    public async Task What_was_paused_in_the_queue_is_not_handed_out_until_it_is_resumed()
    {
        var world = new AnalysisWorld();
        await world.Queue.EnqueueAsync(world.ReadyVideo(), default);
        var analysis = world.Analyses.Items.Single();

        analysis.Pause(world.Clock.GetUtcNow());
        Assert.Null(await world.Processor.ClaimAsync(world.Caller, default));

        analysis.Resume(world.Clock.GetUtcNow().AddMinutes(3));
        Assert.Equal((VideoAnalysisStatus.Pending, 180), (analysis.Status, analysis.PausedSeconds));
        var job = (await world.Processor.ClaimAsync(world.Caller, default))!;
        Assert.Equal((analysis.Id, false, VideoAnalysisStatus.Running), (job.AnalysisId, job.Paused, analysis.Status));
    }

    [Fact]
    public async Task A_worker_that_dies_while_paused_leaves_it_paused_to_start_again_when_resumed()
    {
        var world = new AnalysisWorld();
        await world.Queue.EnqueueAsync(world.ReadyVideo(), default);
        await world.Processor.ClaimAsync(world.Caller, default);
        var analysis = world.Analyses.Items.Single();
        analysis.Pause(world.Clock.GetUtcNow());

        world.Clock.Advance(TimeSpan.FromMinutes(11));
        Assert.Equal(1, (await world.Processor.HeartbeatAsync(world.Other, new AnalyzerHeartbeatRequest(world.Clock.GetUtcNow()), default)).Recovered);
        Assert.Equal((VideoAnalysisStatus.Paused, null, false), (analysis.Status, analysis.WorkerId, analysis.IsWorking));
        Assert.Null(await world.Processor.ClaimAsync(world.Other, default));

        analysis.Resume(world.Clock.GetUtcNow());
        Assert.Equal(VideoAnalysisStatus.Pending, analysis.Status);
    }

    [Fact]
    public async Task The_time_it_spent_paused_does_not_count()
    {
        var world = new AnalysisWorld();
        await world.Queue.EnqueueAsync(world.ReadyVideo(), default);
        var job = (await world.Processor.ClaimAsync(world.Caller, default))!;
        var analysis = world.Analyses.Items.Single();

        // Lo pausan a los 10 minutos, lo reanudan a la media hora y termina 5 minutos después.
        world.Clock.Advance(TimeSpan.FromMinutes(10));
        analysis.Pause(world.Clock.GetUtcNow());
        world.Clock.Advance(TimeSpan.FromMinutes(20));
        analysis.Resume(world.Clock.GetUtcNow());
        world.Clock.Advance(TimeSpan.FromMinutes(5));
        await world.Processor.CompleteAsync(world.Caller, job.AnalysisId, VideoAnalysisSamples.Result(job.JobRunId), default);

        Assert.Equal((VideoAnalysisStatus.Ready, 1200), (analysis.Status, analysis.PausedSeconds));
        Assert.Contains("en 15 min", world.Jobs.Finished!.Value.Summary);
    }
}
