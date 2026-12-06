using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Atilen.Application.Abstractions.Videos;
using Atilen.Application.Videos;
using Atilen.Domain.Clubs;
using Atilen.Domain.Common;
using Atilen.Domain.Highlights;
using Atilen.Domain.Matches;
using Atilen.Domain.Teams;
using Atilen.Domain.Videos;

namespace Atilen.Application.Highlights;

// Recorta las jugadas guardadas de una en una, en el servicio de vídeo. ffmpeg lee del almacén solo el tramo de la jugada
// (por su enlace firmado), lo recodifica para cortar en el fotograma exacto y saca la portada; el recorte se publica junto
// a los vídeos del club, en su carpeta «jugadas». Si el vídeo del partido se ha borrado antes de recortarla, la jugada se
// queda sin poder prepararse.
public sealed class HighlightRenderer(
    IHighlightClipStore clips,
    IHighlightStore highlights,
    IMatchVideoStore videos,
    IMatchStore matches,
    ITeamStore teams,
    IClubStore clubs,
    IVideoStorage storage,
    IVideoClipper clipper,
    IOptions<HighlightOptions> options,
    IUnitOfWork unitOfWork,
    TimeProvider clock,
    ILogger<HighlightRenderer> logger)
{
    private const int PurgeBatch = 50;
    private static readonly TimeSpan SourceLinkLifetime = TimeSpan.FromHours(1);

    public bool IsAvailable => clipper.IsAvailable;

    public async Task<HighlightClip?> ClaimNextAsync(CancellationToken cancellationToken)
    {
        var clip = await clips.GetNextPendingAsync(options.Value.MaxAttempts, cancellationToken);
        if (clip is null) return null;

        clip.StartRendering(clock.GetUtcNow());
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return clip;
    }

    public async Task<int> RequeueInterruptedAsync(CancellationToken cancellationToken)
    {
        var interrupted = await clips.GetRenderingAsync(cancellationToken);
        foreach (var clip in interrupted) clip.Requeue();
        if (interrupted.Count > 0) await unitOfWork.SaveChangesAsync(cancellationToken);
        return interrupted.Count;
    }

    public async Task RenderAsync(HighlightClip clip, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        var video = await videos.GetByIdAsync(clip.VideoId, cancellationToken);
        if (video is null || video.IsDeleted)
        {
            clip.Abandon("El vídeo del partido se eliminó antes de preparar la jugada.", clock.GetUtcNow());
            await unitOfWork.SaveChangesAsync(cancellationToken);
            return;
        }

        var work = storage.NewWorkFile(".mp4");
        var posterWork = storage.NewWorkFile(".jpg");
        VideoLocalCopy? copy = null;
        string? published = null;
        try
        {
            var link = await storage.ProcessingLinkAsync(video.StorageKey, SourceLinkLifetime, cancellationToken);
            var source = link?.AbsoluteUri ?? (copy = await storage.LocalCopyAsync(video.StorageKey, cancellationToken)).Path;
            var profile = new TranscodeProfile(settings.Crf, settings.Preset, settings.MaxHeight, settings.AudioKbps);

            var result = await clipper.CutAsync(source, work, (double)clip.StartSeconds, (double)clip.DurationSeconds, profile, cancellationToken);
            var poster = await clipper.PosterAsync(work, posterWork, result.DurationSeconds / 2, settings.PosterHeight, cancellationToken);

            published = await storage.PublishAsync(work, await ObjectNameAsync(clip, video, cancellationToken), "video/mp4", cancellationToken);
            clip.Rendered(published, result.SizeBytes, result.Height, clock.GetUtcNow());
            clips.AddPoster(HighlightPoster.For(clip.Id, poster));
            await unitOfWork.SaveChangesAsync(cancellationToken);
            published = null;
            logger.LogInformation("Jugada {Clip}: recortada ({Seconds} s, {Height}p, {Size} KB)",
                clip.Id, clip.DurationSeconds, result.Height, result.SizeBytes / 1024);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Apagado del servicio: vuelve a la cola al arrancar (RequeueInterruptedAsync).
            await HighlightClipRelease.DeleteFileAsync(storage, published);
            throw;
        }
        catch (Exception ex)
        {
            await HighlightClipRelease.DeleteFileAsync(storage, published);
            logger.LogError(ex, "Jugada {Clip}: no se pudo recortar (intento {Attempt})", clip.Id, clip.Attempts);
            if (clip.Status == HighlightClipStatus.Rendering)
            {
                clip.Fail(ex is VideoTranscodeException ? ex.Message : "No se pudo preparar la jugada.", settings.MaxAttempts, clock.GetUtcNow());
                try
                {
                    await unitOfWork.SaveChangesAsync(CancellationToken.None);
                }
                catch (Exception saveError)
                {
                    logger.LogWarning(saveError, "Jugada {Clip}: no se pudo guardar el fallo; vuelve a la cola al arrancar", clip.Id);
                }
            }
        }
        finally
        {
            if (copy is not null) await copy.DisposeAsync();
            storage.DiscardWorkFile(work);
            storage.DiscardWorkFile(posterWork);
        }
    }

    // Recortes que ya no tiene ninguna cuenta desde hace un rato: se borran con su archivo para que dejen de ocupar.
    public async Task<int> PurgeUnusedAsync(CancellationToken cancellationToken)
    {
        var olderThan = clock.GetUtcNow().AddHours(-Math.Max(1, options.Value.UnusedHours));
        var unused = await clips.GetUnusedAsync(olderThan, PurgeBatch, cancellationToken);
        var removed = new List<string?>();
        foreach (var clip in unused)
        {
            if (await HighlightClipRelease.ReleaseIfUnusedAsync(clip, highlights, clips, cancellationToken))
                removed.Add(clip.StorageKey);
        }
        if (removed.Count == 0) return 0;

        await unitOfWork.SaveChangesAsync(cancellationToken);
        foreach (var key in removed) await HighlightClipRelease.DeleteFileAsync(storage, key);
        return removed.Count;
    }

    // Junto a los vídeos del club, en su carpeta «jugadas»: «2026-11-30-vallobin-vs-astur-jugada-12m34s».
    private async Task<VideoObjectName> ObjectNameAsync(HighlightClip clip, MatchVideo video, CancellationToken cancellationToken)
    {
        var at = TimeSpan.FromSeconds((double)clip.StartSeconds);
        var suffix = $"-jugada-{(int)at.TotalMinutes}m{at.Seconds:00}s";
        var match = await matches.GetByIdAsync(clip.MatchId, cancellationToken);
        if (match is null)
            return new VideoObjectName("jugadas", $"jugada{suffix}", ".mp4");

        var name = await VideoObjectNames.ForAsync(clip.TeamId, match, video.Part, ".mp4", clubs, teams, cancellationToken);
        return name with { Folder = $"{name.Folder}/jugadas", Stem = $"{name.Stem}{suffix}" };
    }
}
