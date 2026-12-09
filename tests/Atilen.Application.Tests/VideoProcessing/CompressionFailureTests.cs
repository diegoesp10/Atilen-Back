using Atilen.Application.Abstractions.Videos;
using Atilen.Domain.Videos;

namespace Atilen.Application.Tests.VideoProcessing;

// Lo que corta una compresión: un fallo, el apagado del servicio o que borren el vídeo a mitad.
public class CompressionFailureTests
{
    [Fact]
    public async Task Failed_compression_keeps_serving_the_original_and_is_not_retried_forever()
    {
        var world = new VideoProcessingWorld(maxAttempts: 1);
        var video = world.Upload();
        world.Transcoder.Probe = new VideoProbe(5400, 1920, 1080, 8_000_000, "h264", "aac", "mp4");
        world.Transcoder.Failure = new VideoTranscodeException("ffmpeg devolvió 1: sin espacio");

        await world.Processor.ClaimNextAsync(default);
        await world.Processor.ProcessAsync(video, default);

        Assert.Equal(VideoStatus.Failed, video.Status);
        Assert.Equal("original.webm", video.StorageKey);
        Assert.Equal("ffmpeg devolvió 1: sin espacio", video.ProcessingError);
        Assert.Empty(world.Storage.Deleted);
        Assert.False(world.Jobs.Finished!.Value.Succeeded);
        Assert.Equal("ffmpeg devolvió 1: sin espacio", world.Jobs.Finished!.Value.Error);
        Assert.Null(await world.Processor.ClaimNextAsync(default));
    }

    [Fact]
    public async Task Shutdown_mid_compression_puts_the_video_back_in_the_queue()
    {
        var world = new VideoProcessingWorld();
        var video = world.Upload();
        world.Transcoder.Probe = new VideoProbe(5400, 1920, 1080, 8_000_000, "h264", "aac", "mp4");
        using var stopping = new CancellationTokenSource();
        world.Transcoder.OnTranscode = () => stopping.Cancel();

        await world.Processor.ClaimNextAsync(default);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => world.Processor.ProcessAsync(video, stopping.Token));

        Assert.Equal(VideoStatus.Uploaded, video.Status);
        Assert.Equal(0, video.ProcessingAttempts);
        Assert.Empty(world.Storage.Deleted);
    }

    [Fact]
    public async Task Deleting_the_video_while_compressing_discards_the_work_without_touching_it()
    {
        var world = new VideoProcessingWorld();
        var video = world.Upload();
        world.Transcoder.Probe = new VideoProbe(5400, 1920, 1080, 8_000_000, "h264", "aac", "mp4");
        using var deleted = new CancellationTokenSource();
        world.Transcoder.OnTranscode = () =>
        {
            world.Videos.DeletedIds.Add(video.Id);
            deleted.Cancel();
        };

        await world.Processor.ClaimNextAsync(default);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => world.Processor.ProcessAsync(video, deleted.Token));

        Assert.Equal(VideoStatus.Processing, video.Status);
        Assert.Empty(world.Storage.Deleted);
        Assert.False(world.Jobs.Finished!.Value.Succeeded);
    }
}
