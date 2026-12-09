namespace Atilen.Domain.Videos;

// Un intento fallido: el motivo para el cuerpo técnico, su causa y, si el trabajador lo sabe, qué analizador lo intentó
// (un análisis fallido no deja analisis.json, que es de donde sale en los que terminan).
public sealed record VideoAnalysisFailure(string Error, VideoAnalysisFailureCause Cause, string? AnalyzerName = null, string? AnalyzerVersion = null);
