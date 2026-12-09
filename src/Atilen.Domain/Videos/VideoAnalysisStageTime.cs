namespace Atilen.Domain.Videos;

// Lo que tardó una etapa del análisis, sin contar las pausas. Current: es la etapa en la que está ahora (lo que lleva).
public sealed record VideoAnalysisStageTime(string Stage, int Seconds, bool Current = false);
