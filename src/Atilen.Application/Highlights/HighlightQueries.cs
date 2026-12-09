using System.ComponentModel;
using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Abstractions.Videos;
using Atilen.Application.Common;
using Atilen.Application.Videos;
using Atilen.Domain.Clubs;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Highlights;
using Atilen.Domain.Squads;
using Atilen.Domain.Videos;
using FluentValidation;

namespace Atilen.Application.Highlights;

// La biblioteca de jugadas de la cuenta (técnico o jugador), de la más nueva a la más antigua.
public sealed record ListMyHighlightsQuery : IQuery<IReadOnlyList<HighlightDto>>;

internal sealed class ListMyHighlightsHandler(ICurrentUser currentUser, IHighlightStore highlights, HighlightCards cards)
    : IQueryHandler<ListMyHighlightsQuery, IReadOnlyList<HighlightDto>>
{
    public async Task<IReadOnlyList<HighlightDto>> Handle(ListMyHighlightsQuery query, CancellationToken cancellationToken)
    {
        var owner = HighlightOwners.Current(currentUser);
        var mine = await highlights.GetByOwnerAsync(owner.UserId, cancellationToken);
        return await cards.ManyAsync(mine.OrderByDescending(h => h.CreatedAt).ToList(), cancellationToken);
    }
}

public sealed record HighlightEditorDto(
    [property: Description("Puede guardar jugadas de este vídeo: el cuerpo técnico vigente y los jugadores en activo de la plantilla.")]
    bool CanCreate,
    [property: Description("Elige los protagonistas y puede mandársela a ellos: el cuerpo técnico. Al jugador, el protagonista es él.")]
    bool CanChoosePlayers,
    decimal MinSeconds,
    decimal MaxSeconds,
    [property: Description("Las jugadas que tiene, las que le cubre el club del vídeo y si puede guardar otra.")]
    HighlightQuotaDto Quota,
    [property: Description("Jugadores en activo de la plantilla del vídeo (al jugador, solo él).")]
    IReadOnlyList<HighlightRecipientDto> Players);

// Lo que necesita el editor de jugadas de un vídeo: si se puede, los límites y los protagonistas posibles.
public sealed record GetHighlightEditorQuery(Guid VideoId) : IQuery<HighlightEditorDto>;

internal sealed class GetHighlightEditorHandler(
    ICurrentUser currentUser,
    IMatchVideoStore videos,
    ISquadStore squads,
    IClubStore clubs,
    HighlightAllowances allowances,
    TimeProvider clock) : IQueryHandler<GetHighlightEditorQuery, HighlightEditorDto>
{
    public async Task<HighlightEditorDto> Handle(GetHighlightEditorQuery query, CancellationToken cancellationToken)
    {
        var owner = HighlightOwners.Current(currentUser);
        var video = await videos.GetByIdAsync(query.VideoId, cancellationToken);
        if (video is null || video.IsDeleted)
            throw new NotFoundException(ErrorCode.VideoNotFound, query.VideoId);

        var squad = await squads.GetByIdAsync(video.SquadId, cancellationToken);
        var staff = squad is not null && SquadAccess.IsStaff(squad, currentUser, clock);
        var member = squad is not null && SquadAccess.IsMember(squad, currentUser);
        var club = squad is null || (!staff && !member) ? null : await clubs.GetByTeamAsync(squad.TeamId, cancellationToken);
        var quota = (await allowances.ForAsync(owner, club, cancellationToken)).ToDto();
        if (squad is null || club is null)
            return new HighlightEditorDto(false, false, HighlightClip.MinSeconds, HighlightClip.MaxSeconds, quota, []);

        var candidates = staff
            ? squad.ActivePlayers
            : squad.ActivePlayers.Where(p => p.PlayerId == currentUser.PlayerId);
        var players = candidates
            .OrderBy(p => p.FullName, StringComparer.CurrentCulture)
            .Select(p => new HighlightRecipientDto(p.Id, p.FullName, p.Position, p.IsLinked, false, false))
            .ToList();
        return new HighlightEditorDto(true, staff, HighlightClip.MinSeconds, HighlightClip.MaxSeconds, quota, players);
    }
}

// A quién se le puede mandar una jugada del técnico: los jugadores en activo de la plantilla del vídeo, con si tienen cuenta,
// si ya la tienen y si les queda sitio.
public sealed record GetHighlightRecipientsQuery(Guid HighlightId) : IQuery<HighlightRecipientsDto>;

internal sealed class GetHighlightRecipientsHandler(
    ICurrentUser currentUser,
    IHighlightStore highlights,
    IHighlightClipStore clips,
    ISquadStore squads,
    IClubStore clubs,
    Atilen.Domain.Players.IPlayerStore players,
    HighlightAllowances allowances,
    TimeProvider clock) : IQueryHandler<GetHighlightRecipientsQuery, HighlightRecipientsDto>
{
    public async Task<HighlightRecipientsDto> Handle(GetHighlightRecipientsQuery query, CancellationToken cancellationToken)
    {
        var highlight = await HighlightOwners.OwnedAsync(highlights, query.HighlightId, currentUser, cancellationToken);
        var clip = await clips.GetByIdAsync(highlight.ClipId, cancellationToken)
            ?? throw new NotFoundException(ErrorCode.HighlightNotFound, query.HighlightId);
        var squad = await squads.GetByIdAsync(clip.SquadId, cancellationToken);
        if (highlight.OwnerCoachId is null || squad is null || !SquadAccess.IsStaff(squad, currentUser, clock))
            throw new ForbiddenException(ErrorCode.HighlightSendNotAllowed);

        var holders = (await highlights.GetByClipAsync(clip.Id, cancellationToken)).Select(h => h.OwnerUserId).ToHashSet();
        var linked = squad.ActivePlayers.Select(p => p.PlayerId).OfType<Guid>().Distinct().ToList();
        var userOf = (await players.GetByIdsAsync(linked, cancellationToken)).ToDictionary(p => p.Id, p => p.UserId);
        var club = await clubs.GetByTeamAsync(squad.TeamId, cancellationToken);
        var room = await allowances.ForAsync(userOf.Select(a => HighlightOwner.Player(a.Value, a.Key)).ToList(), club, cancellationToken);
        var protagonists = highlight.Players.Select(p => p.SquadPlayerId).ToHashSet();

        var rows = squad.ActivePlayers
            .Select(p =>
            {
                var account = p.PlayerId is { } id && userOf.TryGetValue(id, out var userId) ? userId : (Guid?)null;
                return new HighlightRecipientDto(p.Id, p.FullName, p.Position, account is not null,
                    account is { } user && holders.Contains(user), protagonists.Contains(p.Id),
                    account is not { } owner || room[owner].CanSave);
            })
            .OrderByDescending(r => r.Protagonist)
            .ThenBy(r => r.Name, StringComparer.CurrentCulture)
            .ToList();
        return new HighlightRecipientsDto(highlight.Id, rows);
    }
}

// El reproductor no puede mandar el JWT: pide el recorte con un ticket, como los vídeos. La cuenta dueña o, en las de un
// jugador, el club del vídeo.
public sealed record IssueHighlightTicketCommand(Guid HighlightId) : ICommand<HighlightTicketDto>;

internal sealed class IssueHighlightTicketValidator : AbstractValidator<IssueHighlightTicketCommand>
{
    public IssueHighlightTicketValidator() => RuleFor(x => x.HighlightId).NotEmpty();
}

internal sealed class IssueHighlightTicketHandler(
    ICurrentUser currentUser,
    IHighlightStore highlights,
    IHighlightClipStore clips,
    IClubStore clubs,
    IVideoTickets tickets) : ICommandHandler<IssueHighlightTicketCommand, HighlightTicketDto>
{
    public async Task<HighlightTicketDto> Handle(IssueHighlightTicketCommand command, CancellationToken cancellationToken)
    {
        var highlight = await HighlightOwners.ViewableAsync(highlights, clips, clubs, command.HighlightId, currentUser, cancellationToken);
        var clip = await clips.GetByIdAsync(highlight.ClipId, cancellationToken);
        if (clip is null || !clip.IsReady)
            throw new ConflictException(ErrorCode.HighlightNotReady);

        // Va a nombre de la dueña: el enlace deja de valer si la jugada se borra (también cuando lo pide el club).
        var (ticket, expiresAt) = tickets.Issue(highlight.Id, highlight.OwnerUserId);
        return new HighlightTicketDto(highlight.Id, ticket, expiresAt);
    }
}

public sealed record OpenHighlightStreamQuery(Guid HighlightId, string Ticket) : IQuery<VideoStreamDto>;

internal sealed class OpenHighlightStreamHandler(
    IVideoTickets tickets,
    IHighlightStore highlights,
    IHighlightClipStore clips,
    IVideoStorage storage) : IQueryHandler<OpenHighlightStreamQuery, VideoStreamDto>
{
    private const string ContentType = "video/mp4";

    public async Task<VideoStreamDto> Handle(OpenHighlightStreamQuery query, CancellationToken cancellationToken)
    {
        // El ticket es de esta jugada y de su dueña (la jugada puede haberse borrado o cambiado de manos desde entonces).
        var grant = tickets.Resolve(query.Ticket);
        if (grant is null || grant.VideoId != query.HighlightId || grant.Download)
            throw new ForbiddenException(ErrorCode.VideoTicketInvalid);

        var highlight = await highlights.GetByIdAsync(query.HighlightId, cancellationToken);
        if (highlight is null || !highlight.IsOwnedBy(grant.UserId))
            throw new NotFoundException(ErrorCode.HighlightNotFound, query.HighlightId);

        var clip = await clips.GetByIdAsync(highlight.ClipId, cancellationToken);
        if (clip is null || !clip.IsReady)
            throw new ConflictException(ErrorCode.HighlightNotReady);

        var fileName = $"{HighlightFileNames.Of(highlight.Title)}.mp4";
        if (await storage.DirectLinkAsync(clip.StorageKey!, new VideoLink(ContentType, null), cancellationToken) is { } link)
            return new VideoStreamDto(null, ContentType, fileName, clip.SizeBytes, link);

        return new VideoStreamDto(await storage.OpenReadAsync(clip.StorageKey!, cancellationToken), ContentType, fileName, clip.SizeBytes);
    }
}

public sealed record GetHighlightPosterQuery(Guid HighlightId) : IQuery<HighlightPosterDto>;

internal sealed class GetHighlightPosterHandler(ICurrentUser currentUser, IHighlightStore highlights, IHighlightClipStore clips, IClubStore clubs)
    : IQueryHandler<GetHighlightPosterQuery, HighlightPosterDto>
{
    public async Task<HighlightPosterDto> Handle(GetHighlightPosterQuery query, CancellationToken cancellationToken)
    {
        var highlight = await HighlightOwners.ViewableAsync(highlights, clips, clubs, query.HighlightId, currentUser, cancellationToken);
        var poster = await clips.GetPosterAsync(highlight.ClipId, cancellationToken)
            ?? throw new NotFoundException(ErrorCode.HighlightNotFound, query.HighlightId);
        return new HighlightPosterDto(poster.Content);
    }
}

internal static class HighlightFileNames
{
    public static string Of(string title) => VideoObjectNames.Slug(title, "jugada");
}
