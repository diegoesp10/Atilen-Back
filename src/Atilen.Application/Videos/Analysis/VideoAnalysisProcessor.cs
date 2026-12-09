using System.Globalization;
using System.Text.Json;
using Atilen.Application.Abstractions.Videos;
using Atilen.Application.Common;
using Atilen.Application.Jobs;
using Atilen.Domain.Common;
using Atilen.Domain.Matches;
using Atilen.Domain.OfficialSheets;
using Atilen.Domain.Teams;
using Atilen.Domain.Videos;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Atilen.Application.Videos.Analysis;

// La cola de análisis vista desde el servicio de vídeo, que es quien la guarda: el trabajador de análisis (en el equipo
// con la GPU, por /media/analyzer) pide el siguiente vídeo, cuenta cómo va y recibe si sigue, se pausa o lo deja, y al
// final devuelve la propuesta o el fallo. Los vídeos se analizan de uno en uno por trabajador (la GPU es una). Si falla,
// el vídeo y el acta siguen como estaban: el análisis queda fallido con el motivo y se puede volver a pedir. Lo que un
// trabajador deja a medias al morir (sin latido durante Analysis:LeaseMinutes) vuelve a la cola.
public sealed partial class VideoAnalysisProcessor(
    IMatchVideoAnalysisStore analyses,
    IMatchVideoStore videos,
    IMatchStore matches,
    ITeamStore teams,
    IOfficialSheetStore sheets,
    IVideoAnalyzerHeartbeatStore heartbeats,
    IAnalyzerVideoLinks links,
    IVideoStorage storage,
    IVideoJobLog jobs,
    IOptions<VideoAnalysisOptions> options,
    IUnitOfWork unitOfWork,
    TimeProvider clock,
    ILogger<VideoAnalysisProcessor> logger)
{
    private static readonly CultureInfo Spanish = CultureInfo.GetCultureInfo("es-ES");

    // El trabajador pregunta cada pocos segundos (así nota enseguida una pausa o una cancelación); sin nada nuevo que
    // contar, el latido del análisis se guarda como mucho cada tanto.
    internal static readonly TimeSpan BeatSaveInterval = TimeSpan.FromSeconds(15);

    // Si al guardar la fila ha cambiado (una pausa pedida desde la app a la vez), se relee y se vuelve a aplicar.
    private const int MaxRetries = 3;

    private int MaxAttempts => Math.Max(1, options.Value.MaxAttempts);

    private TimeSpan Lease => TimeSpan.FromMinutes(Math.Max(2, options.Value.LeaseMinutes));

    private TimeSpan DownloadLink => TimeSpan.FromMinutes(Math.Max(5, options.Value.DownloadLinkMinutes));

    // El latido del trabajador (la app avisa si no hay ninguno encendido) y, de paso, lo que otros dejaron a medias.
    public async Task<AnalyzerHeartbeatResponse> HeartbeatAsync(AnalyzerCaller caller, AnalyzerHeartbeatRequest request, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var startedAt = request.StartedAt > now || request.StartedAt < now.AddDays(-30) ? now : request.StartedAt;
        await heartbeats.BeatAsync(caller.WorkerId, startedAt, now, cancellationToken);
        return new AnalyzerHeartbeatResponse(await RecoverAsync(caller, request.Fresh, cancellationToken));
    }

    // Al pararse con orden se despide: la app deja de contar con él enseguida, sin esperar a que caduque el latido.
    public Task ForgetAsync(AnalyzerCaller caller, CancellationToken cancellationToken) =>
        heartbeats.RemoveAsync(caller.WorkerId, cancellationToken);

    // El siguiente vídeo de la cola (o el que ya tenía este mismo proceso, si lo vuelve a pedir: perdió la respuesta o se
    // reinició la conexión); null si no hay nada que hacer.
    public async Task<AnalyzerJob?> ClaimAsync(AnalyzerCaller caller, CancellationToken cancellationToken)
    {
        await RecoverAsync(caller, fresh: false, cancellationToken);

        var now = clock.GetUtcNow();
        var analysis = (await analyses.GetRunningAsync(cancellationToken)).FirstOrDefault(a => a.WorkerId == caller.WorkerId);
        if (analysis is not null)
        {
            logger.LogInformation("Vídeo {Video}: se vuelve a entregar a {Worker}, que ya lo tenía", analysis.VideoId, caller.WorkerId);
        }
        else
        {
            analysis = await analyses.GetNextPendingAsync(MaxAttempts, cancellationToken);
            if (analysis is null) return null;

            analysis.Start(now, caller.WorkerId);
            try
            {
                await unitOfWork.SaveChangesAsync(cancellationToken);
            }
            catch (ConcurrentChangeException)
            {
                // Otro trabajador se lo quedó antes: el siguiente, en la próxima vuelta.
                await analyses.DiscardChangesAsync(analysis, CancellationToken.None);
                return null;
            }
        }

        var video = await videos.GetByIdAsync(analysis.VideoId, cancellationToken);
        if (video is null || video.IsDeleted)
        {
            analysis.Fail(new VideoAnalysisFailure("El vídeo se ha eliminado.", VideoAnalysisFailureCause.VideoDeleted), now);
            await TrySaveAsync();
            return null;
        }

        var context = await ContextAsync(video, cancellationToken);
        logger.LogInformation("Vídeo {Video} ({Label}): lo analiza {Worker} (intento {Attempt}){Pitch}{Roster}", video.Id, context.Label, caller.WorkerId, analysis.Attempts,
            context.PitchLengthM is { } length ? $" en un campo de {length:0.#} × {context.PitchWidthM:0.#} m" : "",
            context.Roster is { } roster ? $", con los dorsales del acta oficial ({roster.Teams.Sum(t => t.Players.Count)} jugadores)" : ", sin acta oficial");

        var runId = await jobs.StartedAsync(JobNames.VideoAnalysis, context.Label, cancellationToken);
        var expires = now + DownloadLink;
        return new AnalyzerJob(
            analysis.Id, video.Id, context.Label, context.OurTeam, context.RivalTeam, context.PitchLengthM, context.PitchWidthM, context.Roster,
            analysis.Status == VideoAnalysisStatus.Paused, analysis.Attempts,
            new AnalyzerVideoFile(video.StorageKey, video.SizeBytes, video.ContentType, links.Create(video.Id, expires), expires),
            runId);
    }

    // Lo que cuenta el trabajador (avance, estado, registro) y, de vuelta, si sigue, se pausa o lo deja.
    public async Task<AnalyzerCommand> ReportAsync(AnalyzerCaller caller, Guid analysisId, AnalyzerReport report, CancellationToken cancellationToken)
    {
        var log = (report.Log ?? []).Where(l => !string.IsNullOrWhiteSpace(l)).TakeLast(AnalyzerProtocol.MaxLogLines).ToList();
        var changes = report.Percent is not null || report.Live is not null || log.Count > 0;
        var analysis = await analyses.GetByIdAsync(analysisId, cancellationToken);

        for (var attempt = 0; ; attempt++)
        {
            if (analysis is null || !Ours(analysis, caller)) return AnalyzerCommand.Stop;

            var now = clock.GetUtcNow();
            if (!changes && analysis.HeartbeatAt is { } beat && now - beat < BeatSaveInterval)
                return CommandFor(analysis);

            if (report.Percent is not null || report.Live is not null)
                analysis.ReportLive(report.Percent ?? analysis.Progress, report.Live?.Stage, report.Live is null ? null : LiveJson(report.Live), now);
            foreach (var line in log) analysis.AddLog(line, now);
            analysis.Beat(now);

            try
            {
                await unitOfWork.SaveChangesAsync(cancellationToken);
                return CommandFor(analysis);
            }
            catch (ConcurrentChangeException) when (attempt < MaxRetries)
            {
                if (!await analyses.DiscardChangesAsync(analysis, cancellationToken)) analysis = null;
            }
        }
    }

    // De los vídeos de los que el trabajador guarda copia, los que ya no existen: borra la copia y su carpeta de salida.
    public async Task<AnalyzerGoneResponse> GoneAsync(AnalyzerGoneRequest request, CancellationToken cancellationToken)
    {
        var ids = (request.VideoIds ?? []).Distinct().ToList();
        if (ids.Count > AnalyzerProtocol.MaxGoneIds)
            throw AnalyzerInput.Invalid(nameof(request.VideoIds), $"Como mucho {AnalyzerProtocol.MaxGoneIds} vídeos por consulta.");

        var gone = new List<Guid>();
        foreach (var id in ids)
            if (await videos.GetByIdAsync(id, cancellationToken) is not { IsDeleted: false })
                gone.Add(id);
        return new AnalyzerGoneResponse(gone);
    }

    // El archivo del vídeo para el trabajador que tiene su análisis, con el enlace firmado vigente; null si no (el enlace
    // no vale o caducó, el vídeo ya no está o su análisis no es de quien lo pide).
    public async Task<AnalyzerVideoDownload?> OpenVideoAsync(AnalyzerCaller caller, Guid videoId, long expires, string? signature, CancellationToken cancellationToken)
    {
        if (!links.IsValid(videoId, expires, signature, clock.GetUtcNow())) return null;

        var video = await videos.GetByIdAsync(videoId, cancellationToken);
        if (video is null || video.IsDeleted) return null;
        if (await analyses.GetByVideoAsync(videoId, cancellationToken) is not { } analysis || !Ours(analysis, caller)) return null;

        var contentType = string.IsNullOrWhiteSpace(video.ContentType) ? "video/mp4" : video.ContentType;
        try
        {
            // En R2 el archivo no pasa por este servicio: el trabajador se lo baja del almacén con un enlace firmado, que
            // también admite rangos (y uno nuevo en cada reintento, así que reanuda aunque el anterior haya caducado).
            if (await storage.DirectLinkAsync(video.StorageKey, new VideoLink(contentType, null), cancellationToken) is { } link)
                return new AnalyzerVideoDownload(null, contentType, link);
            return new AnalyzerVideoDownload(await storage.OpenReadAsync(video.StorageKey, cancellationToken), contentType);
        }
        catch (FileNotFoundException)
        {
            logger.LogWarning("Vídeo {Video}: el archivo no está en el almacenamiento y el trabajador no lo puede bajar", videoId);
            return null;
        }
    }

    // Devuelve a la cola (o da por fallidos, si ya no quedan intentos) los análisis «en marcha» de un trabajador que ya no
    // está: los de latido caducado y, en el primer latido de un proceso, los de otro proceso del mismo trabajador en el
    // mismo equipo (Start-Analyzer.ps1 no deja dos a la vez, así que ese murió). Los de quien llama nunca: tras un corte de
    // la red sigue con lo suyo al volver.
    internal async Task<int> RecoverAsync(AnalyzerCaller caller, bool fresh, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var lost = (await analyses.GetRunningAsync(cancellationToken))
            .Where(a => a.WorkerId != caller.WorkerId
                && (a.LeaseExpired(now, Lease) || (fresh && a.WorkerId?.StartsWith(caller.MachinePrefix, StringComparison.OrdinalIgnoreCase) == true)))
            .ToList();
        if (lost.Count == 0) return 0;

        foreach (var analysis in lost)
        {
            logger.LogWarning("Vídeo {Video}: el trabajador {Worker} dejó de dar señales a medias del análisis", analysis.VideoId, analysis.WorkerId ?? "desconocido");
            analysis.Recover(MaxAttempts, now);
        }

        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
            return lost.Count;
        }
        catch (ConcurrentChangeException)
        {
            // Alguna cambió a la vez (una pausa, una cancelación): se mira otra vez en el próximo latido.
            foreach (var analysis in lost) await analyses.DiscardChangesAsync(analysis, CancellationToken.None);
            return 0;
        }
    }

    private static readonly JsonSerializerOptions LiveJsonOptions = new(JsonSerializerDefaults.Web) { DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull };

    internal static string LiveJson(VideoAnalysisLive live) => JsonSerializer.Serialize(live, LiveJsonOptions);

    internal static VideoAnalysisLive? ReadLive(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            return JsonSerializer.Deserialize<VideoAnalysisLive>(json, LiveJsonOptions);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static bool Ours(MatchVideoAnalysis analysis, AnalyzerCaller caller) => analysis.IsWorking && analysis.WorkerId == caller.WorkerId;

    private static AnalyzerCommand CommandFor(MatchVideoAnalysis analysis) =>
        analysis.Status == VideoAnalysisStatus.Paused ? AnalyzerCommand.Pause : AnalyzerCommand.Continue;

    private async Task TrySaveAsync()
    {
        try
        {
            await unitOfWork.SaveChangesAsync(CancellationToken.None);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "No se pudo guardar el estado del análisis");
        }
    }
}

// El archivo que baja el trabajador (con rangos, para reanudar una descarga cortada) o, con los vídeos en R2, el enlace
// firmado del almacén adonde se le redirige (Content null).
public sealed record AnalyzerVideoDownload(Stream? Content, string ContentType, Uri? Redirect = null);
