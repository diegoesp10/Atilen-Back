using Atilen.Infrastructure.Videos.AnalysisWorker;

namespace Atilen.Application.Tests.VideoAnalysis.Worker;

// Las copias locales de los vídeos cuando el trabajador está en otro equipo.
public class LocalCopiesTests
{
    [Fact]
    public async Task On_another_computer_the_video_is_downloaded_once_and_kept_for_the_next_analysis()
    {
        using var disk = new TempFolder();
        var world = new WorkerWorld(disk);
        world.Api.VideoBytes = [1, 2, 3, 4, 5, 6, 7, 8];
        world.Api.DownloadFailures.Enqueue(new AnalyzerServerException(null, "se cortó la descarga", transient: true));
        world.Analyzer.Run = VideoAnalysisSamples.Run();
        var job = WorkerWorld.Job(size: 8);
        // Lo que quedara de otro archivo del mismo vídeo ya no sirve.
        Directory.CreateDirectory(world.Copies.DownloadFolder(job.VideoId));
        var old = Path.Combine(world.Copies.DownloadFolder(job.VideoId), "original.webm");
        File.WriteAllBytes(old, [9]);

        await world.Runner.RunAsync(job, default);

        var video = Path.Combine(world.Copies.DownloadFolder(job.VideoId), "comprimido.mp4");
        Assert.Equal((video, world.Copies.OutputFolder(job.VideoId)), (world.Analyzer.Request!.VideoPath, world.Analyzer.Request.OutputFolder));
        Assert.Equal(world.Api.VideoBytes, File.ReadAllBytes(video));
        Assert.False(File.Exists(old));
        Assert.Equal(2, world.Api.Downloads);
        Assert.Equal($"analisis/{job.VideoId:N}", world.Api.Results.Single().OutputPath);
        Assert.Contains(world.Api.LogLines, l => l.StartsWith("Bajando el vídeo al equipo del analizador", StringComparison.Ordinal));
        Assert.Contains("Vídeo bajado en menos de un minuto.", world.Api.LogLines);

        // Volver a analizarlo no lo baja otra vez.
        await world.Runner.RunAsync(job with { AnalysisId = Guid.NewGuid() }, default);
        Assert.Equal(2, world.Api.Downloads);
    }

    [Fact]
    public async Task The_copies_of_the_videos_the_club_deleted_are_removed_and_nothing_else()
    {
        using var disk = new TempFolder();
        var world = new WorkerWorld(disk);
        var deleted = Guid.NewGuid();
        var kept = Guid.NewGuid();
        Directory.CreateDirectory(world.Copies.DownloadFolder(deleted));
        Directory.CreateDirectory(world.Copies.OutputFolder(deleted));
        Directory.CreateDirectory(world.Copies.DownloadFolder(kept));
        var other = Path.Combine(world.Copies.WorkDirectory, AnalyzerLocalCopies.DownloadsFolder, "no-es-un-video");
        Directory.CreateDirectory(other);
        world.Api.Gone = ids => ids.Where(id => id == deleted).ToList();

        await world.Copies.CleanUpAsync(default);

        Assert.False(Directory.Exists(world.Copies.DownloadFolder(deleted)));
        Assert.False(Directory.Exists(world.Copies.OutputFolder(deleted)));
        Assert.True(Directory.Exists(world.Copies.DownloadFolder(kept)));
        Assert.True(Directory.Exists(other));
        Assert.Equal(new[] { deleted, kept }.Order(), Assert.Single(world.Api.GoneAsked).Order());
    }
}
