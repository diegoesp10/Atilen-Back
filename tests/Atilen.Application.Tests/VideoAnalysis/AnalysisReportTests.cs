using Atilen.Application.Abstractions.Videos;
using Atilen.Application.Videos.Analysis;
using Atilen.Domain.Videos;

namespace Atilen.Application.Tests.VideoAnalysis;

// Los informes del trabajador mientras analiza y las órdenes que le vuelven en la respuesta.
public class AnalysisReportTests
{
    [Fact]
    public async Task What_the_worker_reports_is_saved_and_a_report_with_nothing_new_only_every_few_seconds()
    {
        var world = new AnalysisWorld();
        await world.Queue.EnqueueAsync(world.ReadyVideo(), default);
        var job = (await world.Processor.ClaimAsync(world.Caller, default))!;
        var analysis = world.Analyses.Items.Single();

        Assert.Equal(AnalyzerCommand.Continue, await world.Processor.ReportAsync(world.Caller, job.AnalysisId,
            new AnalyzerReport(Live: new VideoAnalysisLive("teams", false, TeamSamples: 120, TeamSamplesTarget: 400), Log: ["Equipos separados: CD Vallobín de gris", "  "]), default));
        Assert.Equal(("teams", 0), (analysis.Stage, analysis.Progress));
        Assert.Equal("Equipos separados: CD Vallobín de gris", analysis.Log.Single().Text);

        world.Clock.Advance(TimeSpan.FromSeconds(3));
        await world.Processor.ReportAsync(world.Caller, job.AnalysisId,
            new AnalyzerReport(30, new VideoAnalysisLive("tracking", false, VideoSecond: 1500, PlayersTracked: 20, BallSeenPct: 55.5m)), default);
        var live = VideoAnalysisProcessor.ReadLive(analysis.LiveJson)!;
        Assert.Equal(("tracking", 30, (int?)1500, (int?)20, (decimal?)55.5m), (analysis.Stage, analysis.Progress, live.VideoSecond, live.PlayersTracked, live.BallSeenPct));
        Assert.Equal(world.Clock.GetUtcNow(), analysis.HeartbeatAt);

        // Sin nada nuevo, el latido del análisis se guarda como mucho cada 15 s (el trabajador pregunta cada pocos).
        var saves = world.UnitOfWork.Saves;
        world.Clock.Advance(TimeSpan.FromSeconds(3));
        Assert.Equal(AnalyzerCommand.Continue, await world.Processor.ReportAsync(world.Caller, job.AnalysisId, new AnalyzerReport(), default));
        Assert.Equal(saves, world.UnitOfWork.Saves);
        world.Clock.Advance(TimeSpan.FromSeconds(13));
        await world.Processor.ReportAsync(world.Caller, job.AnalysisId, new AnalyzerReport(), default);
        Assert.Equal((saves + 1, (DateTimeOffset?)world.Clock.GetUtcNow()), (world.UnitOfWork.Saves, analysis.HeartbeatAt));
    }

    [Fact]
    public async Task The_answer_to_each_report_carries_the_pause_the_resume_or_the_cancellation_asked_in_the_app()
    {
        var world = new AnalysisWorld();
        await world.Queue.EnqueueAsync(world.ReadyVideo(), default);
        var job = (await world.Processor.ClaimAsync(world.Caller, default))!;
        var analysis = world.Analyses.Items.Single();

        analysis.Pause(world.Clock.GetUtcNow());
        Assert.Equal(AnalyzerCommand.Pause, await world.Processor.ReportAsync(world.Caller, job.AnalysisId, new AnalyzerReport(Live: new VideoAnalysisLive("tracking", true)), default));
        // En pausa sigue siendo suyo: si lo vuelve a pedir, le llega pausado.
        Assert.True((await world.Processor.ClaimAsync(world.Caller, default))!.Paused);

        analysis.Resume(world.Clock.GetUtcNow().AddMinutes(2));
        Assert.Equal(AnalyzerCommand.Continue, await world.Processor.ReportAsync(world.Caller, job.AnalysisId, new AnalyzerReport(), default));

        analysis.Cancel(world.Clock.GetUtcNow());
        var saves = world.UnitOfWork.Saves;
        Assert.Equal(AnalyzerCommand.Stop, await world.Processor.ReportAsync(world.Caller, job.AnalysisId, new AnalyzerReport(40, Log: ["sigue"]), default));
        Assert.Equal(saves, world.UnitOfWork.Saves);
        Assert.Empty(analysis.Log);

        // El trabajador avisa de que ha parado (…/release): se cierra su ejecución y el análisis no vuelve a la cola.
        Assert.False((await world.Processor.ReleaseAsync(world.Caller, job.AnalysisId, new AnalyzerRelease(job.JobRunId), default)).Accepted);
        Assert.Equal(VideoAnalysisStatus.Cancelled, analysis.Status);
        Assert.Contains("detenido", world.Jobs.Finished!.Value.Summary);
        world.Jobs.Finished = null;

        // Lo que mande después ya no se guarda.
        Assert.False((await world.Processor.CompleteAsync(world.Caller, job.AnalysisId, VideoAnalysisSamples.Result(job.JobRunId), default)).Accepted);
        Assert.Equal((VideoAnalysisStatus.Cancelled, null), (analysis.Status, analysis.ProposalJson));
        Assert.Empty(world.Analyses.Crops);
        Assert.False(world.Jobs.Finished!.Value.Succeeded);
        Assert.Contains("detenido", world.Jobs.Finished!.Value.Summary);
    }

    [Fact]
    public async Task Once_the_video_is_deleted_the_worker_is_told_to_stop_and_can_no_longer_download_it()
    {
        var world = new AnalysisWorld();
        var video = world.ReadyVideo();
        await world.Queue.EnqueueAsync(video, default);
        var job = (await world.Processor.ClaimAsync(world.Caller, default))!;
        var (expires, signature) = AnalysisWorld.LinkParts(job.Video.DownloadPath);

        // Al eliminar el vídeo se va también su análisis.
        video.Delete(world.Clock.GetUtcNow());
        world.Analyses.Remove(world.Analyses.Items.Single());

        Assert.Equal(AnalyzerCommand.Stop, await world.Processor.ReportAsync(world.Caller, job.AnalysisId, new AnalyzerReport(50), default));
        Assert.Null(await world.Processor.OpenVideoAsync(world.Caller, video.Id, expires, signature, default));
        Assert.False((await world.Processor.FailAsync(world.Caller, job.AnalysisId, new AnalyzerFailure(job.JobRunId, "La descarga se cortó", false), default)).Accepted);
        Assert.Equal([video.Id], (await world.Processor.GoneAsync(new AnalyzerGoneRequest([video.Id]), default)).Gone);
    }

    [Fact]
    public async Task Nobody_else_can_report_finish_or_release_an_analysis_that_is_not_theirs()
    {
        var world = new AnalysisWorld();
        await world.Queue.EnqueueAsync(world.ReadyVideo(), default);
        var job = (await world.Processor.ClaimAsync(world.Caller, default))!;
        var analysis = world.Analyses.Items.Single();
        var saves = world.UnitOfWork.Saves;

        Assert.Equal(AnalyzerCommand.Stop, await world.Processor.ReportAsync(world.Other, job.AnalysisId, new AnalyzerReport(90), default));
        Assert.False((await world.Processor.CompleteAsync(world.Other, job.AnalysisId, VideoAnalysisSamples.Result(null), default)).Accepted);
        Assert.False((await world.Processor.FailAsync(world.Other, job.AnalysisId, new AnalyzerFailure(null, "Sin GPU", true), default)).Accepted);
        Assert.False((await world.Processor.ReleaseAsync(world.Other, job.AnalysisId, new AnalyzerRelease(null), default)).Accepted);
        Assert.Equal(AnalyzerCommand.Stop, await world.Processor.ReportAsync(world.Caller, Guid.NewGuid(), new AnalyzerReport(), default));

        Assert.Equal((VideoAnalysisStatus.Running, 0, "local@EQUIPO-GPU:4242", saves), (analysis.Status, analysis.Progress, analysis.WorkerId, world.UnitOfWork.Saves));
        Assert.Empty(world.Analyses.Crops);
    }
}
