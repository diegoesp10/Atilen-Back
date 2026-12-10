namespace Atilen.Domain.Videos;

public interface IVideoUploadStore
{
    Task<VideoUploadSession?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<VideoUploadSession>> GetByOwnerAsync(Guid? coachId, Guid? clubId, CancellationToken cancellationToken = default);

    // Todas las subidas sin cerrar: la revisión del almacén no toca sus archivos.
    Task<IReadOnlyList<VideoUploadSession>> GetAllAsync(CancellationToken cancellationToken = default);

    // Subidas sin cerrar ni caducar de las plantillas de unos equipos (null = de todos), con el equipo de cada una: su
    // tamaño ya cuenta en el espacio del club.
    Task<IReadOnlyList<OpenVideoUpload>> GetOpenByTeamsAsync(IReadOnlyCollection<Guid>? teamIds, DateTimeOffset now, CancellationToken cancellationToken = default);

    // Las subidas a medias de las plantillas cerradas antes de la fecha.
    Task<IReadOnlyList<VideoUploadSession>> GetOfSquadsClosedBeforeAsync(DateTimeOffset cutoff, int max, CancellationToken cancellationToken = default);
    void Add(VideoUploadSession session);
    void Remove(VideoUploadSession session);
}
