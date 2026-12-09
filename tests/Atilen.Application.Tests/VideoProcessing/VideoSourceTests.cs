using Atilen.Application.Abstractions.Videos;
using Atilen.Domain.Videos;

namespace Atilen.Application.Tests.VideoProcessing;

// De dónde lee el vídeo cada paso: su enlace firmado o una copia descargada.
public class VideoSourceTests
{
    [Fact]
    public async Task Recompressing_what_barely_shrinks_keeps_the_upload_without_downloading_it()
    {
        var world = new VideoProcessingWorld();
        var video = world.Upload();
        world.Storage.Link = new Uri("https://almacen/original.webm?firma=1");
        world.Transcoder.Probe = new VideoProbe(5760, 1920, 1080, 5_200_000, "h264", "aac", "mov,mp4");
        world.Transcoder.SampledBps = 4_900_000;

        await world.Processor.ClaimNextAsync(default);
        await world.Processor.ProcessAsync(video, default);

        Assert.Equal(VideoStatus.Ready, video.Status);
        Assert.Equal("original.webm", video.StorageKey);
        Assert.Equal(5760, video.DurationSeconds);
        Assert.False(world.Transcoder.TranscodeCalled);
        Assert.Equal(0, world.Storage.CopiesTaken);
        Assert.Empty(world.Storage.Deleted);
        Assert.Equal(["https://almacen/original.webm?firma=1"], world.Transcoder.Probed);
        Assert.Equal("https://almacen/original.webm?firma=1", world.Transcoder.SampledFrom);
        Assert.Equal([1430d, 2870d, 4310d], world.Transcoder.SampleStarts);
        Assert.Contains("se deja tal cual, comprimirlo solo ahorraría un 6 %", world.Jobs.Finished!.Value.Summary);
    }

    [Fact]
    public async Task With_a_link_only_the_full_compression_works_on_a_downloaded_copy()
    {
        var world = new VideoProcessingWorld();
        var video = world.Upload();
        world.Storage.Link = new Uri("https://almacen/original.webm?firma=1");
        world.Transcoder.Probe = new VideoProbe(5760, 1920, 1080, 8_000_000, "h264", "aac", "mov,mp4");
        world.Transcoder.Result = new TranscodeResult(2_000_000_000, 5760.4, 1080);
        int? progressWhilePublishing = null;
        world.Storage.OnPublish = () => progressWhilePublishing = video.ProcessingProgress;

        await world.Processor.ClaimNextAsync(default);
        await world.Processor.ProcessAsync(video, default);

        Assert.Equal(VideoStatus.Ready, video.Status);
        Assert.Equal("new.mp4", video.StorageKey);
        Assert.Equal("https://almacen/original.webm?firma=1", world.Transcoder.SampledFrom);
        Assert.Equal("local/original.webm", world.Transcoder.Source);
        Assert.Equal((1, 1), (world.Storage.CopiesTaken, world.Storage.CopiesReleased));
        Assert.Equal(100, progressWhilePublishing);
    }

    [Fact]
    public async Task A_link_the_tools_cannot_read_falls_back_to_the_downloaded_copy()
    {
        var world = new VideoProcessingWorld();
        var video = world.Upload();
        world.Storage.Link = new Uri("https://almacen/original.webm?firma=1");
        world.Transcoder.Probe = new VideoProbe(5760, 1920, 1080, 8_000_000, "h264", "aac", "mov,mp4");
        world.Transcoder.UnreadableLinks = true;
        world.Transcoder.Result = new TranscodeResult(2_000_000_000, 5760.4, 1080);

        await world.Processor.ClaimNextAsync(default);
        await world.Processor.ProcessAsync(video, default);

        Assert.Equal(VideoStatus.Ready, video.Status);
        Assert.Equal("local/original.webm", world.Transcoder.SampledFrom);
        Assert.Equal("local/original.webm", world.Transcoder.Source);
        Assert.Equal(1, world.Storage.CopiesTaken);
    }
}
