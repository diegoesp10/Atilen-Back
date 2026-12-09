namespace Atilen.Domain.Videos;

// Lo que deja el analizador al terminar: dónde está su carpeta de salida, quién analizó (nombre y versión del analizador)
// y con qué modelos, la propuesta (acta-propuesta.json tal cual) y cuánto se fía uno de ella (fotogramas con balón y con
// el campo calibrado).
public sealed record VideoAnalysisOutcome(
    string OutputPath,
    string AnalyzerName,
    string AnalyzerVersion,
    string Weights,
    string ProposalJson,
    int Frames,
    decimal BallFramesPct,
    decimal CalibratedFramesPct,
    int AnalyzedSeconds,
    decimal? PitchLengthM = null,
    decimal? PitchWidthM = null,
    decimal? ReadFramesPct = null);
