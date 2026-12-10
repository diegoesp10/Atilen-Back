namespace Atilen.Domain.Videos;

public interface IMatchVideoStore
{
    Task<MatchVideo?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<MatchVideo>> GetByMatchAsync(Guid matchId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<MatchVideo>> GetBySquadsAsync(IEnumerable<Guid> squadIds, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<MatchVideo>> GetAllAsync(CancellationToken cancellationToken = default);

    // Los vídeos sin borrar de unos equipos, de todas las temporadas, sin seguirlos: el espacio que ocupa un club.
    Task<IReadOnlyList<MatchVideo>> GetByTeamsAsync(IReadOnlyCollection<Guid> teamIds, CancellationToken cancellationToken = default);

    // Lo que ocupan los vídeos sin borrar de cada equipo (null = de todos), sin cargarlos.
    Task<IReadOnlyDictionary<Guid, long>> SizeByTeamAsync(IReadOnlyCollection<Guid>? teamIds, CancellationToken cancellationToken = default);
    void Add(MatchVideo video);

    // Cola de compresión: el subido hace más tiempo que siga esperando y no haya agotado los intentos.
    Task<MatchVideo?> GetNextPendingAsync(int maxAttempts, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<MatchVideo>> GetProcessingAsync(CancellationToken cancellationToken = default);

    // Leído de la base en el momento, sin pasar por lo que ya esté cargado.
    Task<bool> IsDeletedAsync(Guid id, CancellationToken cancellationToken = default);

    // Los vídeos sin borrar de las plantillas cerradas antes de la fecha (su club se dio de baja y no ha vuelto).
    Task<IReadOnlyList<MatchVideo>> GetLiveOfSquadsClosedBeforeAsync(DateTimeOffset cutoff, int max, CancellationToken cancellationToken = default);

    // Solo el estado y el avance de unos vídeos del partido (sin los borrados), sin cargarlos.
    Task<IReadOnlyList<MatchVideoProgress>> GetProgressAsync(Guid matchId, IReadOnlyCollection<Guid> videoIds, CancellationToken cancellationToken = default);
}
