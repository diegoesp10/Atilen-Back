using Atilen.Application.Videos.Analysis;
using Atilen.Domain.Videos;
using Atilen.Infrastructure.Videos.AnalysisWorker;

namespace Atilen.Application.Tests.VideoAnalysis.Worker;

// La entrega del resultado al servidor: reintentos, recortes que no caben y vídeos que ya no son suyos.
public class ResultDeliveryTests
{
    [Fact]
    public async Task The_result_is_delivered_again_after_a_passing_error_and_a_refused_one_ends_as_a_failure()
    {
        using var disk = new TempFolder();
        var world = new WorkerWorld(disk);
        world.Analyzer.Run = VideoAnalysisSamples.Run();
        var job = WorkerWorld.Job();
        world.Api.CompleteFailures.Enqueue(new AnalyzerServerException(503, "El servidor contestó 503: se está reiniciando", transient: true));

        await world.Runner.RunAsync(job, default);

        Assert.Equal((1, 2), (world.Api.Results.Count, world.Api.CompleteCalls));
        Assert.Empty(world.Api.Failures);

        world.Api.CompleteFailures.Enqueue(new AnalyzerServerException(400, "El servidor contestó 400: la propuesta es de la versión 3", transient: false));
        await world.Runner.RunAsync(job, default);

        var failure = Assert.Single(world.Api.Failures);
        Assert.Equal((true, VideoAnalysisFailureCause.ResultRejected), (failure.Definitive, failure.Cause));
        Assert.StartsWith("El servidor no aceptó el resultado del análisis", failure.Message);
    }

    [Fact]
    public async Task Crops_that_do_not_fit_in_one_request_are_left_out()
    {
        using var disk = new TempFolder();
        var world = new WorkerWorld(disk);
        var crops = Enumerable.Range(1, 30).ToDictionary(i => i, _ => new byte[AnalyzerProtocol.MaxCropBytes]);
        crops[100] = new byte[AnalyzerProtocol.MaxCropBytes + 1];
        world.Analyzer.Run = VideoAnalysisSamples.Run() with { Crops = crops };

        await world.Runner.RunAsync(WorkerWorld.Job(), default);

        var result = world.Api.Results.Single();
        Assert.Equal(Enumerable.Range(1, 24), result.Crops.Select(c => c.Tracklet));
        Assert.True(result.Crops.Sum(c => (long)c.Content.Length) <= AnalyzerProtocol.MaxCropsTotalBytes);
    }

    [Fact]
    public async Task A_video_the_server_does_not_hand_over_goes_back_to_the_queue_unless_the_analysis_is_no_longer_its_own()
    {
        using var disk = new TempFolder();
        var world = new WorkerWorld(disk);
        world.Api.DownloadGone = true;
        var job = WorkerWorld.Job();

        await world.Runner.RunAsync(job, default);

        var failure = Assert.Single(world.Api.Failures);
        Assert.Equal((false, VideoAnalysisFailureCause.Download), (failure.Definitive, failure.Cause));
        Assert.StartsWith("No se pudo bajar el vídeo del servidor", failure.Message);

        world.Api.Answer = _ => AnalyzerCommand.Stop;
        await world.Runner.RunAsync(job, default);
        Assert.Single(world.Api.Failures);
        Assert.Single(world.Api.Releases);
    }
}
