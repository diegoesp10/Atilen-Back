using Atilen.Application.Abstractions.Videos;
using Atilen.Application.Videos.Analysis;
using Atilen.Domain.Videos;

namespace Atilen.Application.Tests.VideoAnalysis;

// El resultado del análisis y sus fallos: qué se guarda, qué se reintenta y qué se rechaza.
public class AnalysisResultTests
{
    [Fact]
    public async Task The_result_leaves_the_proposal_its_quality_the_models_and_the_crops_and_closes_the_job()
    {
        var world = new AnalysisWorld();
        var video = world.ReadyVideo();
        await world.Queue.EnqueueAsync(video, default);
        var job = (await world.Processor.ClaimAsync(world.Caller, default))!;
        var analysis = world.Analyses.Items.Single();
        await world.Processor.ReportAsync(world.Caller, job.AnalysisId, new AnalyzerReport(40, new VideoAnalysisLive("tracking", false, VideoSecond: 900)), default);

        Assert.True((await world.Processor.CompleteAsync(world.Caller, job.AnalysisId, VideoAnalysisSamples.Result(job.JobRunId), default)).Accepted);

        Assert.Equal((VideoAnalysisStatus.Ready, 100, null), (analysis.Status, analysis.Progress, analysis.LiveJson));
        Assert.Equal(VideoAnalysisSamples.Run().ProposalJson, analysis.ProposalJson);
        Assert.Equal(((decimal?)19.3m, (decimal?)67.1m, (int?)1500, "Ojeador 0.1.0", "analysis/abc"),
            (analysis.BallFramesPct, analysis.CalibratedFramesPct, analysis.Frames, analysis.Analyzer, analysis.OutputPath));
        Assert.Equal("Balón: RF-DETR Medium (rfdetr-balon-20261117-v2, PyTorch, huella 7ac16f16) · Campo: RF-DETR Keypoint", analysis.Weights);
        Assert.True(analysis.LowQuality);
        Assert.Equal([696, 781], world.Analyses.Crops[analysis.Id].Select(c => c.Tracklet));

        var finished = world.Jobs.Finished!.Value;
        Assert.True(finished.Succeeded);
        Assert.Contains("CD Vallobín - Real Titánico (partido completo): 2 jugadores seguidos", finished.Summary);
        Assert.Contains("19,3 %", finished.Summary);

        // Terminado ya no es de nadie: ni se vuelve a entregar ni se baja el vídeo con el enlace de antes.
        Assert.Null(await world.Processor.ClaimAsync(world.Caller, default));
        var (expires, signature) = AnalysisWorld.LinkParts(job.Video.DownloadPath);
        Assert.Null(await world.Processor.OpenVideoAsync(world.Caller, video.Id, expires, signature, default));
    }

    [Fact]
    public async Task A_failure_of_the_analysis_itself_is_not_retried_and_the_video_is_untouched()
    {
        var world = new AnalysisWorld();
        var video = world.ReadyVideo();
        await world.Queue.EnqueueAsync(video, default);
        var job = (await world.Processor.ClaimAsync(world.Caller, default))!;
        var analysis = world.Analyses.Items.Single();

        var ack = await world.Processor.FailAsync(world.Caller, job.AnalysisId,
            new AnalyzerFailure(job.JobRunId, "Este equipo no tiene una GPU que el analizador pueda usar (torch no ve CUDA): el vídeo no se analiza.", Definitive: true), default);

        Assert.True(ack.Accepted);
        Assert.Equal(VideoAnalysisStatus.Failed, analysis.Status);
        Assert.StartsWith("Este equipo no tiene una GPU", analysis.Error);
        Assert.Null(analysis.ProposalJson);
        Assert.Equal((VideoStatus.Ready, "comprimido.mp4"), (video.Status, video.StorageKey));
        Assert.False(world.Jobs.Finished!.Value.Succeeded);
        Assert.StartsWith("Este equipo no tiene una GPU", world.Jobs.Finished!.Value.Error);
        // No se reintenta solo: lo vuelve a pedir el cuerpo técnico.
        Assert.Null(await world.Processor.ClaimAsync(world.Caller, default));
    }

    [Fact]
    public async Task A_passing_failure_is_retried_while_attempts_remain()
    {
        var world = new AnalysisWorld();
        await world.Queue.EnqueueAsync(world.ReadyVideo(), default);
        var job = (await world.Processor.ClaimAsync(world.Caller, default))!;
        var analysis = world.Analyses.Items.Single();

        await world.Processor.FailAsync(world.Caller, job.AnalysisId, new AnalyzerFailure(job.JobRunId, "La descarga del vídeo se cortó\n  tres veces", false), default);

        Assert.Equal((VideoAnalysisStatus.Pending, 1, "La descarga del vídeo se cortó tres veces"), (analysis.Status, analysis.Attempts, analysis.Error));
        Assert.Contains("se vuelve a intentar", world.Jobs.Finished!.Value.Summary);

        job = (await world.Processor.ClaimAsync(world.Caller, default))!;
        await world.Processor.FailAsync(world.Caller, job.AnalysisId, new AnalyzerFailure(job.JobRunId, "Otra vez", false), default);

        Assert.Equal((VideoAnalysisStatus.Failed, 2), (analysis.Status, analysis.Attempts));
        Assert.Contains("no se pudo analizar", world.Jobs.Finished!.Value.Summary);
    }

    [Fact]
    public async Task What_could_not_be_read_from_the_file_is_kept_and_lowers_the_quality()
    {
        var world = new AnalysisWorld();
        await world.Queue.EnqueueAsync(world.ReadyVideo(), default);
        var job = (await world.Processor.ClaimAsync(world.Caller, default))!;

        await world.Processor.CompleteAsync(world.Caller, job.AnalysisId,
            VideoAnalysisSamples.Result(job.JobRunId) with { BallFramesPct = 80m, CalibratedFramesPct = 90m, ReadFramesPct = 82.5m }, default);

        var analysis = world.Analyses.Items.Single();
        Assert.Equal((VideoAnalysisStatus.Ready, (decimal?)82.5m, true), (analysis.Status, analysis.ReadFramesPct, analysis.LowQuality));
        Assert.Contains("82,5 %", world.Jobs.Finished!.Value.Summary);
    }

    [Fact]
    public async Task A_result_this_app_cannot_read_is_refused_and_the_analysis_stays_as_it_was()
    {
        var world = new AnalysisWorld();
        await world.Queue.EnqueueAsync(world.ReadyVideo(), default);
        var job = (await world.Processor.ClaimAsync(world.Caller, default))!;
        var result = VideoAnalysisSamples.Result(job.JobRunId);
        var heavy = Enumerable.Range(0, 25).Select(i => new AnalyzerCrop(i, new byte[AnalyzerProtocol.MaxCropBytes])).ToList();

        var version = await Assert.ThrowsAsync<FluentValidation.ValidationException>(() =>
            world.Processor.CompleteAsync(world.Caller, job.AnalysisId, result with { ProposalJson = """{ "version": 3, "jugadores": [] }""" }, default));
        Assert.Contains("versión 3", version.Errors.Single().ErrorMessage);
        await Assert.ThrowsAsync<FluentValidation.ValidationException>(() =>
            world.Processor.CompleteAsync(world.Caller, job.AnalysisId, result with { ProposalJson = "no es json" }, default));
        var crops = await Assert.ThrowsAsync<FluentValidation.ValidationException>(() =>
            world.Processor.CompleteAsync(world.Caller, job.AnalysisId, result with { Crops = heavy }, default));
        Assert.Contains("12 MB", crops.Errors.Single().ErrorMessage);

        var analysis = world.Analyses.Items.Single();
        Assert.Equal((VideoAnalysisStatus.Running, null), (analysis.Status, analysis.ProposalJson));
        Assert.Null(world.Jobs.Finished);
    }
}
