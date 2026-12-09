namespace Atilen.Domain.Videos;

public interface IMatchVideoAnalysisStore
{
    Task<MatchVideoAnalysis?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task<MatchVideoAnalysis?> GetByVideoAsync(Guid videoId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<MatchVideoAnalysis>> GetByVideosAsync(IEnumerable<Guid> videoIds, CancellationToken cancellationToken = default);
    void Add(MatchVideoAnalysis analysis);
    void Remove(MatchVideoAnalysis analysis);

    // Cola de análisis: el pedido hace más tiempo que siga esperando, de un vídeo que no se haya eliminado.
    Task<MatchVideoAnalysis?> GetNextPendingAsync(int maxAttempts, CancellationToken cancellationToken = default);
    // Los que tiene algún trabajador de análisis: analizándose o en pausa a medias.
    Task<IReadOnlyList<MatchVideoAnalysis>> GetRunningAsync(CancellationToken cancellationToken = default);

    // Guarda el análisis terminado con sus recortes en una sola transacción (los de la pasada anterior se van a la vez).
    Task SaveResultAsync(Guid analysisId, IReadOnlyCollection<VideoAnalysisCrop> crops, CancellationToken cancellationToken = default);

    // Olvida lo que no se pudo guardar y vuelve a leer la fila tal como está en la base; false si ya no existe.
    Task<bool> DiscardChangesAsync(MatchVideoAnalysis analysis, CancellationToken cancellationToken = default);
    Task<byte[]?> GetCropAsync(Guid analysisId, int tracklet, CancellationToken cancellationToken = default);

    // La salida de error del intento: sustituye a la que hubiera y se guarda con lo demás al guardar los cambios.
    Task SetDiagnosticsAsync(Guid analysisId, int attempt, string text, DateTimeOffset now, CancellationToken cancellationToken = default);
    Task<VideoAnalysisDiagnostics?> GetDiagnosticsAsync(Guid analysisId, CancellationToken cancellationToken = default);
    Task<IReadOnlySet<int>> GetCropTrackletsAsync(Guid analysisId, CancellationToken cancellationToken = default);

    // Lo justo para la huella del análisis de cada vídeo (no eliminado) de la plantilla en el partido, sin las columnas
    // grandes (propuesta, lo que cuenta en directo, el registro).
    Task<IReadOnlyList<VideoAnalysisStampRow>> GetStampRowsAsync(Guid squadId, Guid matchId, CancellationToken cancellationToken = default);
}
