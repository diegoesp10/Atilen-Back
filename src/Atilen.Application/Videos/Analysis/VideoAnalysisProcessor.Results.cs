using Atilen.Application.Abstractions.Videos;
using Atilen.Application.Common;
using Atilen.Domain.Videos;
using Microsoft.Extensions.Logging;

namespace Atilen.Application.Videos.Analysis;

// El final de un análisis: lo que devuelve el trabajador al terminarlo, al no poder hacerlo o al soltarlo a medias.
public sealed partial class VideoAnalysisProcessor
{
    // El análisis terminado: la propuesta, su calidad, los modelos y los recortes, en una sola transacción. false si ya no
    // era de quien lo manda (cancelado, vídeo eliminado, retomado por otro): no se guarda nada.
    public async Task<AnalyzerAck> CompleteAsync(AnalyzerCaller caller, Guid analysisId, AnalyzerResult result, CancellationToken cancellationToken)
    {
        var proposalJson = AnalyzerInput.ValidProposal(result.ProposalJson);
        var models = AnalyzerInput.ValidModels(result.Models);
        var crops = AnalyzerInput.ValidCrops(result.Crops);

        var analysis = await analyses.GetByIdAsync(analysisId, cancellationToken);
        var label = await LabelAsync(analysis, cancellationToken);
        var outcome = new VideoAnalysisOutcome(
            AnalyzerInput.OutputPath(result.OutputPath, analysis?.VideoId ?? Guid.Empty), result.AnalyzerName, result.AnalyzerVersion, AnalyzerInput.Truncate(VideoAnalysisModel.Describe(models), 500),
            proposalJson, result.Frames, result.BallFramesPct, result.CalibratedFramesPct, result.AnalyzedSeconds, result.PitchLengthM, result.PitchWidthM, result.ReadFramesPct);
        var rows = crops.Select(c => new VideoAnalysisCrop(analysisId, c.Tracklet, c.Content)).ToList();

        for (var attempt = 0; ; attempt++)
        {
            if (analysis is null || !Ours(analysis, caller))
            {
                await StoppedAsync(analysisId, label, result.JobRunId);
                return new AnalyzerAck(false);
            }

            try
            {
                analysis.Complete(outcome, clock.GetUtcNow());
                await analyses.SaveResultAsync(analysis.Id, rows, cancellationToken);
                break;
            }
            catch (ConcurrentChangeException) when (attempt < MaxRetries)
            {
                if (!await analyses.DiscardChangesAsync(analysis, cancellationToken)) analysis = null;
            }
        }

        var minutes = Math.Max(1, (int)Math.Round((clock.GetUtcNow() - (analysis.StartedAt ?? clock.GetUtcNow())).TotalMinutes - analysis.PausedSeconds / 60.0));
        var read = result.ReadFramesPct is { } pct && pct < MatchVideoAnalysis.LowReadFramesPct
            ? string.Create(Spanish, $" Solo se pudo leer el {pct:0.#} % de los fotogramas del tramo.")
            : "";
        var proposal = VideoProposal.Parse(proposalJson);
        var players = proposal.Identified
            ? $"{proposal.Players.Count} jugadores identificados por el dorsal"
            : $"{crops.Count} jugadores seguidos";
        var summary = string.Create(Spanish,
            $"{label}: {players}, balón a la vista en el {result.BallFramesPct:0.#} % de los fotogramas y campo calibrado en el {result.CalibratedFramesPct:0.#} %, en {minutes} min con {analysis.Analyzer}.{read}");
        logger.LogInformation("Vídeo {Video}: {Summary} ({Worker})", analysis.VideoId, summary, caller.WorkerId);
        await jobs.FinishedAsync(result.JobRunId, true, summary, null, CancellationToken.None);
        return new AnalyzerAck(true);
    }

    // No se pudo analizar. Un fallo del propio análisis (sin GPU, vídeo ilegible, analizador colgado) no se reintenta; uno
    // pasajero (la red, el disco) vuelve a la cola mientras queden intentos. El motivo queda en una línea (es lo que lee el
    // cuerpo técnico); la salida de error entera, con su causa, va aparte para el administrador.
    public async Task<AnalyzerAck> FailAsync(AnalyzerCaller caller, Guid analysisId, AnalyzerFailure failure, CancellationToken cancellationToken)
    {
        var message = AnalyzerInput.Truncate(string.Join(' ', (failure.Message ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)), AnalyzerProtocol.MaxFailureLength);
        if (message.Length == 0) message = "El analizador falló sin dar el motivo.";
        var cause = failure.Cause is { } known && Enum.IsDefined(known) ? known : VideoAnalysisFailureCause.Unknown;
        var reported = new VideoAnalysisFailure(message, cause, failure.AnalyzerName, failure.AnalyzerVersion);
        var diagnostics = VideoAnalysisDiagnostics.Clip(failure.Diagnostics);

        var analysis = await analyses.GetByIdAsync(analysisId, cancellationToken);
        var label = await LabelAsync(analysis, cancellationToken);
        var retry = false;
        for (var attempt = 0; ; attempt++)
        {
            if (analysis is null || !Ours(analysis, caller))
            {
                await StoppedAsync(analysisId, label, failure.JobRunId);
                return new AnalyzerAck(false);
            }

            var now = clock.GetUtcNow();
            retry = !failure.Definitive && analysis.Attempts < MaxAttempts;
            if (retry) analysis.RetryLater(reported, now);
            else analysis.Fail(reported, now);
            if (diagnostics.Length > 0) await analyses.SetDiagnosticsAsync(analysis.Id, analysis.Attempts, diagnostics, now, cancellationToken);
            try
            {
                await unitOfWork.SaveChangesAsync(cancellationToken);
                break;
            }
            catch (ConcurrentChangeException) when (attempt < MaxRetries)
            {
                if (!await analyses.DiscardChangesAsync(analysis, cancellationToken)) analysis = null;
            }
        }

        logger.LogWarning("Vídeo {Video} ({Label}): {Worker} no pudo analizarlo{Retry} ({Cause}): {Reason}", analysis.VideoId, label, caller.WorkerId,
            retry ? " (vuelve a la cola)" : "", cause, message);
        await jobs.FinishedAsync(failure.JobRunId, false, retry ? $"{label}: falló (se vuelve a intentar)." : $"{label}: no se pudo analizar.", message, CancellationToken.None);
        return new AnalyzerAck(true);
    }

    // El trabajador se para a medias (apagado, Ctrl+C): vuelve a la cola sin contar el intento; si estaba en pausa, sigue en
    // pausa para empezar de nuevo cuando se reanude.
    public async Task<AnalyzerAck> ReleaseAsync(AnalyzerCaller caller, Guid analysisId, AnalyzerRelease release, CancellationToken cancellationToken)
    {
        var analysis = await analyses.GetByIdAsync(analysisId, cancellationToken);
        var label = await LabelAsync(analysis, cancellationToken);
        for (var attempt = 0; ; attempt++)
        {
            if (analysis is null || !Ours(analysis, caller))
            {
                await StoppedAsync(analysisId, label, release.JobRunId);
                return new AnalyzerAck(false);
            }

            analysis.Requeue();
            try
            {
                await unitOfWork.SaveChangesAsync(cancellationToken);
                break;
            }
            catch (ConcurrentChangeException) when (attempt < MaxRetries)
            {
                if (!await analyses.DiscardChangesAsync(analysis, cancellationToken)) analysis = null;
            }
        }

        logger.LogInformation("Vídeo {Video} ({Label}): {Worker} se ha parado a medias; vuelve a la cola", analysis.VideoId, label, caller.WorkerId);
        await jobs.FinishedAsync(release.JobRunId, false, $"{label}: análisis interrumpido.", null, CancellationToken.None);
        return new AnalyzerAck(true);
    }

    private async Task StoppedAsync(Guid analysisId, string label, Guid? runId)
    {
        logger.LogInformation("Análisis {Analysis} ({Label}): el trabajador lo da por terminado, pero ya no era suyo (cancelado, vídeo eliminado u otro trabajador)", analysisId, label);
        await jobs.FinishedAsync(runId, false, $"{label}: análisis detenido (cancelado o el vídeo cambió mientras se analizaba).", null, CancellationToken.None);
    }
}
