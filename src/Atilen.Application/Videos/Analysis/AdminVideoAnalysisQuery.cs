using System.ComponentModel;
using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Videos;

namespace Atilen.Application.Videos.Analysis;

public sealed record AdminVideoAnalysisStageDto(
    [property: Description("download (bajar el vídeo y arrancar el analizador), models, teams, tracking, plays, review u outputs.")] string Stage,
    [property: Description("Lo que tardó, sin contar las pausas; en la etapa en curso, lo que lleva.")] int Seconds,
    [property: Description("Es la etapa en la que está ahora.")] bool Current);

public sealed record AdminVideoAnalysisDiagnosticsDto(
    [property: Description("El intento en el que se guardó.")] int Attempt,
    DateTimeOffset CapturedAt,
    [property: Description("La salida de error del analizador, sin las rutas de su equipo (<salida>, <analizador> y ~ por la carpeta del usuario).")] string Text);

public sealed record AdminVideoAnalysisDto(
    Guid AnalysisId,
    Guid VideoId,
    VideoAnalysisStatus Status,
    int Progress,
    int Attempts,
    [property: Description("«Ojeador 2.4.0»: el que lo analizó o, si falló, el que lo intentó (si el trabajador lo dijo).")] string? Analyzer,
    [property: Description("Por qué falló el último intento; null si no ha fallado.")] VideoAnalysisFailureCause? FailureCause,
    [property: Description("El motivo tal como lo lee el cuerpo técnico.")] string? Error,
    DateTimeOffset RequestedAt,
    DateTimeOffset? StartedAt,
    DateTimeOffset? FinishedAt,
    [property: Description("Lo que estuvo en pausa (no cuenta en lo que tarda).")] int PausedSeconds,
    [property: Description("El proceso del trabajador que lo tiene o lo tuvo por última vez (nombre@equipo:proceso).")] string? WorkerId,
    [property: Description("Lo que tardó cada etapa del último intento, en orden; si falló, la última es en la que falló.")] IReadOnlyList<AdminVideoAnalysisStageDto> Stages,
    [property: Description("La salida de error del último intento fallido de este análisis; null si no la hay (o es de antes de volver a pedirlo).")] AdminVideoAnalysisDiagnosticsDto? Diagnostics);

// El análisis de un vídeo por dentro, para el administrador: por qué falló, cuánto tardó cada etapa y la salida de error del
// analizador. Lo que ve el cuerpo técnico (la propuesta) va por GET /media/squads/…/analysis.
public sealed record GetAdminVideoAnalysisQuery(Guid VideoId) : IQuery<AdminVideoAnalysisDto>;

internal sealed class GetAdminVideoAnalysisHandler(
    ICurrentUser currentUser,
    IMatchVideoAnalysisStore analyses,
    TimeProvider clock) : IQueryHandler<GetAdminVideoAnalysisQuery, AdminVideoAnalysisDto>
{
    public async Task<AdminVideoAnalysisDto> Handle(GetAdminVideoAnalysisQuery query, CancellationToken cancellationToken)
    {
        AdminVideoStorage.EnsureAdmin(currentUser);

        var analysis = await analyses.GetByVideoAsync(query.VideoId, cancellationToken)
            ?? throw new NotFoundException(ErrorCode.VideoAnalysisNotFound, query.VideoId);
        var diagnostics = await analyses.GetDiagnosticsAsync(analysis.Id, cancellationToken);

        return new AdminVideoAnalysisDto(
            analysis.Id, analysis.VideoId, analysis.Status, analysis.Progress, analysis.Attempts, analysis.Analyzer,
            analysis.FailureCause, analysis.Error, analysis.RequestedAt, analysis.StartedAt, analysis.FinishedAt, analysis.PausedSeconds,
            analysis.WorkerId,
            analysis.StageTimes(clock.GetUtcNow()).Select(t => new AdminVideoAnalysisStageDto(t.Stage, t.Seconds, t.Current)).ToList(),
            // La de una petición anterior (antes de «Volver a analizar») ya no explica nada de este.
            diagnostics is not null && diagnostics.CapturedAt >= analysis.RequestedAt
                ? new AdminVideoAnalysisDiagnosticsDto(diagnostics.Attempt, diagnostics.CapturedAt, diagnostics.Text)
                : null);
    }
}
