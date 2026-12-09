using Atilen.Application.Jobs;
using Atilen.Application.Videos.Analysis;
using Atilen.Domain.Videos;

namespace Atilen.Application.Tests.VideoAnalysis;

// La cola de análisis y el reparto: qué vídeos entran, qué recibe el trabajador que pide uno (con el enlace firmado
// para descargarlo) y qué vídeos ya no existen.
public class AnalysisQueueTests
{
    [Fact]
    public async Task A_ready_video_is_queued_once_and_only_where_the_analysis_is_enabled()
    {
        var world = new AnalysisWorld();
        var video = world.ReadyVideo();

        Assert.True(await world.Queue.EnqueueAsync(video, default));
        Assert.False(await world.Queue.EnqueueAsync(video, default));

        var analysis = Assert.Single(world.Analyses.Items);
        Assert.Equal((video.Id, video.SquadId, video.MatchId, VideoAnalysisStatus.Pending), (analysis.VideoId, analysis.SquadId, analysis.MatchId, analysis.Status));

        var disabled = new AnalysisWorld(enabled: false);
        Assert.False(await disabled.Queue.EnqueueAsync(disabled.ReadyVideo(), default));
        Assert.Empty(disabled.Analyses.Items);
    }

    [Fact]
    public async Task A_video_still_being_compressed_is_not_queued()
    {
        var world = new AnalysisWorld();
        var video = world.Upload();
        video.StartProcessing(AnalysisWorld.Start);

        Assert.False(await world.Queue.EnqueueAsync(video, default));
        Assert.Empty(world.Analyses.Items);
    }

    [Fact]
    public async Task The_worker_gets_what_the_analyzer_needs_and_a_signed_link_that_only_opens_its_own_video()
    {
        var world = new AnalysisWorld();
        var video = world.ReadyVideo();
        world.Home.SetPitch(98.5m, 62m);
        await world.Queue.EnqueueAsync(video, default);

        var job = (await world.Processor.ClaimAsync(world.Caller, default))!;

        var analysis = world.Analyses.Items.Single();
        Assert.Equal((VideoAnalysisStatus.Running, "local@EQUIPO-GPU:4242", 1), (analysis.Status, analysis.WorkerId, analysis.Attempts));
        // Nuestro equipo primero y las medidas del campo del local.
        Assert.Equal((analysis.Id, video.Id, "CD Vallobín - Real Titánico (partido completo)", "CD Vallobín", "Real Titánico", (decimal?)98.5m, (decimal?)62m),
            (job.AnalysisId, job.VideoId, job.Label, job.OurTeam, job.RivalTeam, job.PitchLengthM, job.PitchWidthM));
        Assert.Equal((false, 1, "comprimido.mp4", 3_000_000_000L, "video/mp4"), (job.Paused, job.Attempt, job.Video.StorageKey, job.Video.SizeBytes, job.Video.ContentType));
        Assert.Equal(AnalysisWorld.Start.AddHours(6), job.Video.DownloadExpiresAt);
        Assert.StartsWith($"/media/videos/{video.Id}/analysis/download?expires=", job.Video.DownloadPath);
        Assert.Equal(JobNames.VideoAnalysis, world.Jobs.StartedJob);
        Assert.NotNull(job.JobRunId);

        var (expires, signature) = AnalysisWorld.LinkParts(job.Video.DownloadPath);
        var download = await world.Processor.OpenVideoAsync(world.Caller, video.Id, expires, signature, default);
        Assert.Equal(("video/mp4", "comprimido.mp4"), (download!.ContentType, world.OpenedKey));

        // Ni otro trabajador, ni otro vídeo, ni con la caducidad cambiada o sin firma, ni pasado el plazo.
        Assert.Null(await world.Processor.OpenVideoAsync(world.Other, video.Id, expires, signature, default));
        Assert.Null(await world.Processor.OpenVideoAsync(world.Caller, Guid.NewGuid(), expires, signature, default));
        Assert.Null(await world.Processor.OpenVideoAsync(world.Caller, video.Id, expires + 3600, signature, default));
        Assert.Null(await world.Processor.OpenVideoAsync(world.Caller, video.Id, expires, null, default));
        world.Clock.SetUtcNow(job.Video.DownloadExpiresAt.AddSeconds(1));
        Assert.Null(await world.Processor.OpenVideoAsync(world.Caller, video.Id, expires, signature, default));
    }

    [Fact]
    public async Task With_the_videos_in_R2_the_worker_is_sent_to_a_signed_link_of_the_bucket_after_the_same_checks()
    {
        var world = new AnalysisWorld { DirectLink = new Uri("https://cuenta.r2.cloudflarestorage.com/videos/comprimido.mp4?X-Amz-Signature=abc") };
        var video = world.ReadyVideo();
        await world.Queue.EnqueueAsync(video, default);
        var job = (await world.Processor.ClaimAsync(world.Caller, default))!;
        var (expires, signature) = AnalysisWorld.LinkParts(job.Video.DownloadPath);

        var download = (await world.Processor.OpenVideoAsync(world.Caller, video.Id, expires, signature, default))!;

        // Ni pasa por el servicio de vídeo ni se abre el archivo: el trabajador se lo baja del almacén, con rangos.
        Assert.Equal((world.DirectLink, (Stream?)null, "video/mp4", "comprimido.mp4", (string?)null),
            (download.Redirect, download.Content, download.ContentType, world.LinkedKey, world.OpenedKey));
        // El enlace del almacén solo se da a quien tiene el análisis y con el enlace del trabajo vigente.
        Assert.Null(await world.Processor.OpenVideoAsync(world.Other, video.Id, expires, signature, default));
        Assert.Null(await world.Processor.OpenVideoAsync(world.Caller, video.Id, expires, null, default));
    }

    [Fact]
    public async Task Asking_again_gives_the_same_video_back_and_nothing_to_another_worker()
    {
        var world = new AnalysisWorld();
        await world.Queue.EnqueueAsync(world.ReadyVideo(), default);
        var first = (await world.Processor.ClaimAsync(world.Caller, default))!;

        // Se cortó la conexión antes de la respuesta: el mismo proceso lo vuelve a pedir y recibe el mismo, sin gastar otro intento.
        world.Clock.Advance(TimeSpan.FromMinutes(1));
        var again = (await world.Processor.ClaimAsync(world.Caller, default))!;

        Assert.Equal((first.AnalysisId, 1), (again.AnalysisId, again.Attempt));
        Assert.Null(await world.Processor.ClaimAsync(world.Other, default));
        Assert.Equal((1, "local@EQUIPO-GPU:4242"), (world.Analyses.Items.Single().Attempts, world.Analyses.Items.Single().WorkerId));
    }

    [Fact]
    public async Task A_missing_file_cannot_be_downloaded()
    {
        var world = new AnalysisWorld();
        var video = world.ReadyVideo();
        await world.Queue.EnqueueAsync(video, default);
        var job = (await world.Processor.ClaimAsync(world.Caller, default))!;
        world.FileMissing = true;

        var (expires, signature) = AnalysisWorld.LinkParts(job.Video.DownloadPath);

        Assert.Null(await world.Processor.OpenVideoAsync(world.Caller, video.Id, expires, signature, default));
    }

    [Fact]
    public async Task Away_from_home_the_pitch_is_the_one_of_the_home_team()
    {
        var world = new AnalysisWorld(away: true);
        await world.Queue.EnqueueAsync(world.ReadyVideo(), default);

        var job = (await world.Processor.ClaimAsync(world.Caller, default))!;

        // Nuestro equipo es el visitante y el local no ha apuntado las medidas de su campo.
        Assert.Equal(("Real Titánico", "CD Vallobín", (decimal?)null, (decimal?)null), (job.OurTeam, job.RivalTeam, job.PitchLengthM, job.PitchWidthM));
    }

    [Fact]
    public async Task Only_the_videos_that_were_deleted_or_never_existed_are_gone()
    {
        var world = new AnalysisWorld();
        var kept = world.ReadyVideo();
        var deleted = world.ReadyVideo();
        deleted.Delete(world.Clock.GetUtcNow());
        var unknown = Guid.NewGuid();

        var gone = await world.Processor.GoneAsync(new AnalyzerGoneRequest([kept.Id, deleted.Id, unknown, deleted.Id]), default);

        Assert.Equal([deleted.Id, unknown], gone.Gone);
        await Assert.ThrowsAsync<FluentValidation.ValidationException>(() =>
            world.Processor.GoneAsync(new AnalyzerGoneRequest(Enumerable.Range(0, 201).Select(_ => Guid.NewGuid()).ToList()), default));
    }
}
