using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Highlights;
using Atilen.Application.Referees;
using Atilen.Application.Videos;

namespace Atilen.Repository.Referees;

// El vídeo y la portada de las jugadas adjuntas a las notas a los árbitros. Leen el almacén de R2, así que solo los usa el
// servicio de vídeo: la API no tiene la clave del bucket y nunca crea el almacén, por eso no van en IRefereesRepository.
public interface IRefereeClipMediaRepository
{
    Task<VideoStreamDto> OpenStreamAsync(Guid clipId, CancellationToken cancellationToken = default);
    Task<HighlightPosterDto> GetPosterAsync(Guid clipId, CancellationToken cancellationToken = default);
}

internal sealed class RefereeClipMediaRepository(
    IQueryHandler<OpenRefereeClipStreamQuery, VideoStreamDto> stream,
    IQueryHandler<GetRefereeClipPosterQuery, HighlightPosterDto> poster) : IRefereeClipMediaRepository
{
    public Task<VideoStreamDto> OpenStreamAsync(Guid clipId, CancellationToken cancellationToken = default) =>
        stream.Handle(new OpenRefereeClipStreamQuery(clipId), cancellationToken);

    public Task<HighlightPosterDto> GetPosterAsync(Guid clipId, CancellationToken cancellationToken = default) =>
        poster.Handle(new GetRefereeClipPosterQuery(clipId), cancellationToken);
}
