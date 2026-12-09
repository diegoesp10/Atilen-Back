using Atilen.Application.Abstractions.Videos;
using Atilen.Domain.Videos;

namespace Atilen.Application.Tests.VideoProcessing;

// La compresión de un vídeo subido: cuándo el comprimido sustituye al original, cuándo se queda el original y el
// progreso que se va guardando.
public class VideoCompressionTests
{
    [Fact]
    public async Task Compressed_file_replaces_the_original_which_is_deleted_afterwards()
    {
        var world = new VideoProcessingWorld();
        var video = world.Upload();
        world.Transcoder.Probe = new VideoProbe(5760, 1920, 1080, 8_000_000, "h264", "aac", "mov,mp4");
        world.Transcoder.Result = new TranscodeResult(2_000_000_000, 5760.4, 1080);

        var claimed = await world.Processor.ClaimNextAsync(default);
        Assert.Same(video, claimed);
        Assert.Equal(VideoStatus.Processing, video.Status);

        await world.Processor.ProcessAsync(video, default);

        Assert.Equal(VideoStatus.Ready, video.Status);
        Assert.Equal("new.mp4", video.StorageKey);
        Assert.Equal(2_000_000_000, video.SizeBytes);
        Assert.Equal(6_000_000_000, video.OriginalSizeBytes);
        Assert.Equal("video/mp4", video.ContentType);
        // El archivo comprimido se sigue llamando como el partido, ahora en .mp4.
        Assert.Equal("Partido.mp4", video.FileName);
        Assert.Equal(5760, video.DurationSeconds);
        Assert.Equal(1080, video.Height);
        Assert.Equal(["original.webm"], world.Storage.Deleted);
        Assert.Null(video.ProcessingError);
        Assert.True(world.Jobs.Finished!.Value.Succeeded);
        Assert.Contains("CD Vallobín - Real Titánico (partido completo)", world.Jobs.Finished!.Value.Summary);
        Assert.Null(await world.Processor.ClaimNextAsync(default));

        // ffmpeg comprime la copia local del original, que se suelta al acabar, y el comprimido va a la carpeta del equipo
        // (sin club con cuenta) con el nombre del partido.
        Assert.Equal("local/original.webm", world.Transcoder.Source);
        Assert.Equal(1, world.Storage.CopiesReleased);
        var published = Assert.Single(world.Storage.Published);
        Assert.Equal("equipos/cd-vallobin", published.Folder);
        Assert.Equal("2026-11-02-cd-vallobin-vs-real-titanico", published.Stem);
        Assert.Equal(".mp4", published.Extension);
    }

    [Fact]
    public async Task Progress_is_saved_at_most_every_few_seconds()
    {
        var world = new VideoProcessingWorld();
        var video = world.Upload();
        world.Transcoder.Probe = new VideoProbe(100, 1920, 1080, 8_000_000, "h264", "aac", "mp4");
        world.Transcoder.Result = new TranscodeResult(1_000_000, 100, 1080);
        world.Transcoder.ProgressSteps = [10, 20, 30];
        world.Transcoder.BeforeProgress = () => world.Clock.Advance(TimeSpan.FromSeconds(3));

        await world.Processor.ClaimNextAsync(default);
        var savesBefore = world.UnitOfWork.Saves;
        await world.Processor.ProcessAsync(video, default);

        // 10 % (3 s, no), 20 % (6 s, sí), 30 % (9 s, no), el 100 % mientras se guarda el comprimido y el final.
        Assert.Equal(savesBefore + 3, world.UnitOfWork.Saves);
    }

    // Uno corto no pasa por la prueba: si sale más pesado y el original ya se ve en el navegador, se queda el original.
    [Fact]
    public async Task A_short_clip_that_comes_out_heavier_keeps_the_original()
    {
        var world = new VideoProcessingWorld();
        var video = world.Upload();
        world.Transcoder.Probe = new VideoProbe(25, 1920, 1080, 20_000_000, "h264", null, "mov,mp4");
        world.Transcoder.Result = new TranscodeResult(7_000_000_000, 25, 1080);

        await world.Processor.ClaimNextAsync(default);
        await world.Processor.ProcessAsync(video, default);

        Assert.True(world.Transcoder.TranscodeCalled);
        Assert.Equal(VideoStatus.Ready, video.Status);
        Assert.Equal("original.webm", video.StorageKey);
        Assert.Equal(6_000_000_000, video.SizeBytes);
        Assert.Null(video.OriginalSizeBytes);
        Assert.Empty(world.Storage.Published);
        Assert.Empty(world.Storage.Deleted);
        Assert.Equal(["work.mp4"], world.Storage.WorkDiscarded);
        Assert.Equal(1, world.Storage.CopiesReleased);
        Assert.True(world.Jobs.Finished!.Value.Succeeded);
        Assert.Contains("se deja tal cual, comprimido ocupaba más", world.Jobs.Finished!.Value.Summary);
    }

    // Uno que el navegador no reproduce necesita el comprimido aunque pese más.
    [Fact]
    public async Task A_heavier_compression_still_replaces_what_the_browser_cannot_play()
    {
        var world = new VideoProcessingWorld();
        var video = world.Upload();
        world.Transcoder.Probe = new VideoProbe(25, 1920, 1080, 20_000_000, "hevc", "aac", "mov,mp4");
        world.Transcoder.Result = new TranscodeResult(7_000_000_000, 25, 1080);

        await world.Processor.ClaimNextAsync(default);
        await world.Processor.ProcessAsync(video, default);

        Assert.Equal(VideoStatus.Ready, video.Status);
        Assert.Equal("new.mp4", video.StorageKey);
        Assert.Equal(7_000_000_000, video.SizeBytes);
        Assert.Empty(world.Storage.WorkDiscarded);
    }

    [Fact]
    public async Task Light_upload_is_kept_and_nothing_is_deleted()
    {
        var world = new VideoProcessingWorld();
        var video = world.Upload();
        world.Transcoder.Probe = new VideoProbe(5400, 1920, 1080, 3_000_000, "h264", "aac", "mov,mp4");

        await world.Processor.ClaimNextAsync(default);
        await world.Processor.ProcessAsync(video, default);

        Assert.Equal(VideoStatus.Ready, video.Status);
        Assert.Equal("original.webm", video.StorageKey);
        Assert.Null(video.OriginalSizeBytes);
        Assert.Equal(5400, video.DurationSeconds);
        Assert.Empty(world.Storage.Deleted);
        Assert.False(world.Transcoder.TranscodeCalled);
    }
}
