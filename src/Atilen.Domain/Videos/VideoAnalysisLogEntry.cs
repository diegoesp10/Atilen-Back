namespace Atilen.Domain.Videos;

// Una línea del registro del análisis: cada cosa que el analizador va sabiendo («Equipos separados…», «En pausa…»).
public sealed record VideoAnalysisLogEntry(DateTimeOffset At, string Text);
