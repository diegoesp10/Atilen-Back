using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Abstractions.Videos;
using Atilen.Application.Common;
using Atilen.Application.Videos;
using Atilen.Domain.Clubs;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Highlights;
using FluentValidation;

namespace Atilen.Application.Highlights;

public sealed record ClubClipTicketDto(Guid ClipId, string Ticket, DateTimeOffset ExpiresAt);

// La cuenta del club ve los recortes de jugadas de los vídeos de sus equipos desde su espacio de vídeo: los paga y ya puede
// ver el partido entero, así que no depende de quién guardó la jugada (cuerpo técnico, jugador o nota a un árbitro).
internal static class ClubClips
{
    public static async Task<(Club Club, HighlightClip Clip)> OfCurrentClubAsync(
        ICurrentUser user, IClubStore clubs, IHighlightClipStore clips, Guid clipId, CancellationToken cancellationToken)
    {
        var club = await Resolvers.CurrentClubAsync(user, clubs, cancellationToken);
        var clip = await clips.GetByIdAsync(clipId, cancellationToken);
        if (clip is null || club.Teams.All(t => t.TeamId != clip.TeamId))
            throw new NotFoundException(ErrorCode.HighlightNotFound, clipId);
        return (club, clip);
    }
}

public sealed record IssueClubClipTicketCommand(Guid ClipId) : ICommand<ClubClipTicketDto>;

internal sealed class IssueClubClipTicketValidator : AbstractValidator<IssueClubClipTicketCommand>
{
    public IssueClubClipTicketValidator() => RuleFor(x => x.ClipId).NotEmpty();
}

internal sealed class IssueClubClipTicketHandler(
    ICurrentUser currentUser,
    IClubStore clubs,
    IHighlightClipStore clips,
    IVideoTickets tickets) : ICommandHandler<IssueClubClipTicketCommand, ClubClipTicketDto>
{
    public async Task<ClubClipTicketDto> Handle(IssueClubClipTicketCommand command, CancellationToken cancellationToken)
    {
        var (club, clip) = await ClubClips.OfCurrentClubAsync(currentUser, clubs, clips, command.ClipId, cancellationToken);
        if (!clip.IsReady) throw new ConflictException(ErrorCode.HighlightNotReady);

        var (ticket, expiresAt) = tickets.Issue(clip.Id, club.UserId);
        return new ClubClipTicketDto(clip.Id, ticket, expiresAt);
    }
}

public sealed record OpenClubClipStreamQuery(Guid ClipId, string Ticket) : IQuery<VideoStreamDto>;

internal sealed class OpenClubClipStreamHandler(
    IVideoTickets tickets,
    IHighlightClipStore clips,
    IVideoStorage storage) : IQueryHandler<OpenClubClipStreamQuery, VideoStreamDto>
{
    private const string ContentType = "video/mp4";

    public async Task<VideoStreamDto> Handle(OpenClubClipStreamQuery query, CancellationToken cancellationToken)
    {
        // El ticket es de este recorte, y solo para verlo: lo emitió la cuenta del club tras comprobar que es de sus equipos.
        var grant = tickets.Resolve(query.Ticket);
        if (grant is null || grant.VideoId != query.ClipId || grant.Download)
            throw new ForbiddenException(ErrorCode.VideoTicketInvalid);

        var clip = await clips.GetByIdAsync(query.ClipId, cancellationToken)
            ?? throw new NotFoundException(ErrorCode.HighlightNotFound, query.ClipId);
        if (!clip.IsReady) throw new ConflictException(ErrorCode.HighlightNotReady);

        var fileName = $"{HighlightFileNames.Of("jugada")}.mp4";
        if (await storage.DirectLinkAsync(clip.StorageKey!, new VideoLink(ContentType, null), cancellationToken) is { } link)
            return new VideoStreamDto(null, ContentType, fileName, clip.SizeBytes, link);

        return new VideoStreamDto(await storage.OpenReadAsync(clip.StorageKey!, cancellationToken), ContentType, fileName, clip.SizeBytes);
    }
}

public sealed record GetClubClipPosterQuery(Guid ClipId) : IQuery<HighlightPosterDto>;

internal sealed class GetClubClipPosterHandler(ICurrentUser currentUser, IClubStore clubs, IHighlightClipStore clips)
    : IQueryHandler<GetClubClipPosterQuery, HighlightPosterDto>
{
    public async Task<HighlightPosterDto> Handle(GetClubClipPosterQuery query, CancellationToken cancellationToken)
    {
        var (_, clip) = await ClubClips.OfCurrentClubAsync(currentUser, clubs, clips, query.ClipId, cancellationToken);
        var poster = await clips.GetPosterAsync(clip.Id, cancellationToken)
            ?? throw new NotFoundException(ErrorCode.HighlightNotFound, query.ClipId);
        return new HighlightPosterDto(poster.Content);
    }
}
