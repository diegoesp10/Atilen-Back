using System.ComponentModel;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Highlights;
using Atilen.Application.Videos;
using Atilen.Domain.Highlights;

namespace Atilen.Repository.Highlights;

public sealed record CreateHighlightRequest(
    [property: Description("Segundo del vídeo del partido en el que empieza (a la décima).")]
    decimal StartSeconds,
    [property: Description("Segundo en el que acaba: entre 3 y 60 s después del inicio.")]
    decimal EndSeconds,
    string Title,
    HighlightKind Kind,
    [property: Description("Manual (cortada viendo el vídeo) u Ojeador (guardada desde una acción del análisis).")]
    HighlightOrigin Origin,
    [property: Description("Protagonistas (fichas en activo de la plantilla del vídeo); solo los pone el cuerpo técnico: al jugador se le pone él.")]
    IReadOnlyList<Guid>? PlayerIds,
    [property: Description("Solo el cuerpo técnico: mandársela también a los protagonistas que tengan cuenta.")]
    bool SendToPlayers = false)
{
    internal CreateHighlightCommand ToCommand(Guid videoId) =>
        new(videoId, StartSeconds, EndSeconds, Title, Kind, Origin, PlayerIds ?? [], SendToPlayers);
}

public sealed record UpdateHighlightRequest(
    string Title,
    HighlightKind Kind,
    [property: Description("Protagonistas, solo en las del cuerpo técnico; null los deja como estaban.")]
    IReadOnlyList<Guid>? PlayerIds)
{
    internal UpdateHighlightCommand ToCommand(Guid highlightId) => new(highlightId, Title, Kind, PlayerIds);
}

public sealed record SendHighlightRequest(
    [property: Description("Fichas de la plantilla del vídeo a las que mandarla: les llega a las que tienen cuenta.")]
    IReadOnlyList<Guid> SquadPlayerIds)
{
    internal SendHighlightCommand ToCommand(Guid highlightId) => new(highlightId, SquadPlayerIds);
}

// Lo que atiende el servicio de vídeo de las jugadas destacadas: guardarlas, la biblioteca, mandarlas y verlas.
public interface IHighlightsRepository
{
    Task<HighlightEditorDto> GetEditorAsync(Guid videoId, CancellationToken cancellationToken = default);
    Task<HighlightDto> CreateAsync(Guid videoId, CreateHighlightRequest request, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<HighlightDto>> ListMineAsync(CancellationToken cancellationToken = default);
    Task<HighlightQuotaDto> GetMyQuotaAsync(CancellationToken cancellationToken = default);
    Task<ClubHighlightsDto> GetClubAsync(CancellationToken cancellationToken = default);
    Task<HighlightDto> UpdateAsync(Guid highlightId, UpdateHighlightRequest request, CancellationToken cancellationToken = default);
    Task<bool> DeleteAsync(Guid highlightId, CancellationToken cancellationToken = default);
    Task<HighlightRecipientsDto> GetRecipientsAsync(Guid highlightId, CancellationToken cancellationToken = default);
    Task<HighlightSendResultDto> SendAsync(Guid highlightId, SendHighlightRequest request, CancellationToken cancellationToken = default);
    Task<HighlightTicketDto> IssueTicketAsync(Guid highlightId, CancellationToken cancellationToken = default);
    Task<VideoStreamDto> OpenStreamAsync(Guid highlightId, string ticket, CancellationToken cancellationToken = default);
    Task<HighlightPosterDto> GetPosterAsync(Guid highlightId, CancellationToken cancellationToken = default);
    Task<ClubClipTicketDto> IssueClubClipTicketAsync(Guid clipId, CancellationToken cancellationToken = default);
    Task<VideoStreamDto> OpenClubClipStreamAsync(Guid clipId, string ticket, CancellationToken cancellationToken = default);
    Task<HighlightPosterDto> GetClubClipPosterAsync(Guid clipId, CancellationToken cancellationToken = default);
}

internal sealed class HighlightsRepository(
    IQueryHandler<GetHighlightEditorQuery, HighlightEditorDto> editor,
    ICommandHandler<CreateHighlightCommand, HighlightDto> create,
    IQueryHandler<ListMyHighlightsQuery, IReadOnlyList<HighlightDto>> listMine,
    IQueryHandler<GetMyHighlightQuotaQuery, HighlightQuotaDto> quota,
    IQueryHandler<GetClubHighlightsQuery, ClubHighlightsDto> club,
    ICommandHandler<UpdateHighlightCommand, HighlightDto> update,
    ICommandHandler<DeleteHighlightCommand, bool> delete,
    IQueryHandler<GetHighlightRecipientsQuery, HighlightRecipientsDto> recipients,
    ICommandHandler<SendHighlightCommand, HighlightSendResultDto> send,
    ICommandHandler<IssueHighlightTicketCommand, HighlightTicketDto> issueTicket,
    IQueryHandler<OpenHighlightStreamQuery, VideoStreamDto> openStream,
    IQueryHandler<GetHighlightPosterQuery, HighlightPosterDto> poster,
    ICommandHandler<IssueClubClipTicketCommand, ClubClipTicketDto> issueClubClipTicket,
    IQueryHandler<OpenClubClipStreamQuery, VideoStreamDto> openClubClipStream,
    IQueryHandler<GetClubClipPosterQuery, HighlightPosterDto> clubClipPoster) : IHighlightsRepository
{
    public Task<HighlightEditorDto> GetEditorAsync(Guid videoId, CancellationToken cancellationToken = default) =>
        editor.Handle(new GetHighlightEditorQuery(videoId), cancellationToken);

    public Task<HighlightDto> CreateAsync(Guid videoId, CreateHighlightRequest request, CancellationToken cancellationToken = default) =>
        create.Handle(request.ToCommand(videoId), cancellationToken);

    public Task<IReadOnlyList<HighlightDto>> ListMineAsync(CancellationToken cancellationToken = default) =>
        listMine.Handle(new ListMyHighlightsQuery(), cancellationToken);

    public Task<HighlightQuotaDto> GetMyQuotaAsync(CancellationToken cancellationToken = default) =>
        quota.Handle(new GetMyHighlightQuotaQuery(), cancellationToken);

    public Task<ClubHighlightsDto> GetClubAsync(CancellationToken cancellationToken = default) =>
        club.Handle(new GetClubHighlightsQuery(), cancellationToken);

    public Task<HighlightDto> UpdateAsync(Guid highlightId, UpdateHighlightRequest request, CancellationToken cancellationToken = default) =>
        update.Handle(request.ToCommand(highlightId), cancellationToken);

    public Task<bool> DeleteAsync(Guid highlightId, CancellationToken cancellationToken = default) =>
        delete.Handle(new DeleteHighlightCommand(highlightId), cancellationToken);

    public Task<HighlightRecipientsDto> GetRecipientsAsync(Guid highlightId, CancellationToken cancellationToken = default) =>
        recipients.Handle(new GetHighlightRecipientsQuery(highlightId), cancellationToken);

    public Task<HighlightSendResultDto> SendAsync(Guid highlightId, SendHighlightRequest request, CancellationToken cancellationToken = default) =>
        send.Handle(request.ToCommand(highlightId), cancellationToken);

    public Task<HighlightTicketDto> IssueTicketAsync(Guid highlightId, CancellationToken cancellationToken = default) =>
        issueTicket.Handle(new IssueHighlightTicketCommand(highlightId), cancellationToken);

    public Task<VideoStreamDto> OpenStreamAsync(Guid highlightId, string ticket, CancellationToken cancellationToken = default) =>
        openStream.Handle(new OpenHighlightStreamQuery(highlightId, ticket), cancellationToken);

    public Task<HighlightPosterDto> GetPosterAsync(Guid highlightId, CancellationToken cancellationToken = default) =>
        poster.Handle(new GetHighlightPosterQuery(highlightId), cancellationToken);

    public Task<ClubClipTicketDto> IssueClubClipTicketAsync(Guid clipId, CancellationToken cancellationToken = default) =>
        issueClubClipTicket.Handle(new IssueClubClipTicketCommand(clipId), cancellationToken);

    public Task<VideoStreamDto> OpenClubClipStreamAsync(Guid clipId, string ticket, CancellationToken cancellationToken = default) =>
        openClubClipStream.Handle(new OpenClubClipStreamQuery(clipId, ticket), cancellationToken);

    public Task<HighlightPosterDto> GetClubClipPosterAsync(Guid clipId, CancellationToken cancellationToken = default) =>
        clubClipPoster.Handle(new GetClubClipPosterQuery(clipId), cancellationToken);
}
