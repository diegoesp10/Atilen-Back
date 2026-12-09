using Atilen.Application.Abstractions.Videos;
using Atilen.Domain.Videos;
using static Atilen.Application.Tests.VideoProcessing.VideoProcessingWorld;

namespace Atilen.Application.Tests.VideoProcessing;

// La cola de vídeos: lo que pasa al análisis al acabar y lo que se vuelve a encolar al arrancar.
public class ProcessingQueueTests
{
    [Fact]
    public async Task A_video_that_ends_ready_enters_the_analysis_queue_and_a_failed_one_does_not()
    {
        var world = new VideoProcessingWorld(analysis: true);
        var video = world.Upload();
        world.Transcoder.Probe = new VideoProbe(5760, 1920, 1080, 8_000_000, "h264", "aac", "mov,mp4");
        world.Transcoder.Result = new TranscodeResult(2_000_000_000, 5760.4, 1080);

        await world.Processor.ClaimNextAsync(default);
        await world.Processor.ProcessAsync(video, default);

        var queued = Assert.Single(world.Analyses.Items);
        Assert.Equal((video.Id, VideoAnalysisStatus.Pending, null), (queued.VideoId, queued.Status, queued.WorkerId));

        var failing = new VideoProcessingWorld(maxAttempts: 1, analysis: true);
        var broken = failing.Upload();
        failing.Transcoder.Probe = new VideoProbe(5400, 1920, 1080, 8_000_000, "h264", "aac", "mp4");
        failing.Transcoder.Failure = new VideoTranscodeException("ffmpeg devolvió 1");

        await failing.Processor.ClaimNextAsync(default);
        await failing.Processor.ProcessAsync(broken, default);

        Assert.Empty(failing.Analyses.Items);
    }

    [Fact]
    public async Task Interrupted_videos_are_requeued_when_the_service_starts()
    {
        var world = new VideoProcessingWorld();
        var video = world.Upload();
        video.StartProcessing(Start);

        Assert.Equal(1, await world.Processor.RequeueInterruptedAsync(default));
        Assert.Equal(VideoStatus.Uploaded, video.Status);
    }
}
