using FluentValidation;
using Microsoft.Extensions.Options;
using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Abstractions.Videos;
using Atilen.Application.Common;
using Atilen.Application.Licensing;
using Atilen.Application.Videos;
using Atilen.Domain.Clubs;
using Atilen.Domain.Coaches;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Highlights;
using Atilen.Domain.Squads;
using Atilen.Domain.Videos;

namespace Atilen.Application.Highlights;

// Guardar una jugada de un vídeo en la biblioteca propia. Pueden el cuerpo técnico vigente y los jugadores en activo de la
// plantilla que subió el vídeo (el club no tiene biblioteca; quien lo ve con un pase, tampoco: no es su contenido).
public sealed record CreateHighlightCommand(
    Guid VideoId,
    decimal StartSeconds,
    decimal EndSeconds,
    string Title,
    HighlightKind Kind,
    HighlightOrigin Origin,
    IReadOnlyList<Guid> PlayerIds,
    bool SendToPlayers) : ICommand<HighlightDto>;

internal sealed class CreateHighlightValidator : AbstractValidator<CreateHighlightCommand>
{
    public CreateHighlightValidator()
    {
        RuleFor(x => x.VideoId).NotEmpty();
        RuleFor(x => x.Title).NotEmpty().MaximumLength(Highlight.MaxTitleLength);
        RuleFor(x => x.Kind).IsInEnum();
        RuleFor(x => x.Origin).Must(o => o is HighlightOrigin.Manual or HighlightOrigin.Ojeador)
            .WithCatalogMessage(ErrorCode.HighlightKindInvalid);
        RuleFor(x => x.PlayerIds).NotNull().Must(p => p.Count <= Highlight.MaxPlayers)
            .WithCatalogMessage(ErrorCode.HighlightTooManyPlayers, Highlight.MaxPlayers);
    }
}

internal sealed class CreateHighlightHandler(
    ICurrentUser currentUser,
    IMatchVideoStore videos,
    ISquadStore squads,
    IClubStore clubs,
    ICoachStore coaches,
    IHighlightClipStore clips,
    IHighlightStore highlights,
    HighlightSending sending,
    HighlightCards cards,
    ILicenseGate gate,
    ClubVideoSpace space,
    VideoStorageAlerts storageAlerts,
    IHighlightRenderSignal rendering,
    HighlightAllowances allowances,
    IUnitOfWork unitOfWork,
    TimeProvider clock) : ICommandHandler<CreateHighlightCommand, HighlightDto>
{
    // Lo que se reserva si no se sabe cuánto ocupa el vídeo por segundo (unos 5 Mbit/s, un 1080p comprimido).
    private const long FallbackBytesPerSecond = 625_000;

    public async Task<HighlightDto> Handle(CreateHighlightCommand command, CancellationToken cancellationToken)
    {
        var owner = HighlightOwners.Current(currentUser);
        var video = await videos.GetByIdAsync(command.VideoId, cancellationToken);
        if (video is null || video.IsDeleted)
            throw new NotFoundException(ErrorCode.VideoNotFound, command.VideoId);

        var squad = await squads.GetByIdAsync(video.SquadId, cancellationToken)
            ?? throw new NotFoundException(ErrorCode.VideoNotFound, command.VideoId);
        var staff = SquadAccess.IsStaff(squad, currentUser, clock);
        if (!staff && !SquadAccess.IsMember(squad, currentUser))
            throw new ForbiddenException(ErrorCode.HighlightNotAllowed);

        var protagonists = HighlightProtagonists.For(squad, currentUser, command.PlayerIds);
        var club = await clubs.GetByTeamAsync(squad.TeamId, cancellationToken)
            ?? throw new ConflictException(ErrorCode.VideoClubRequired);
        var allowance = await allowances.ForAsync(owner, club, cancellationToken);
        allowance.EnsureCanSave();

        var (start, end) = HighlightClip.Range(command.StartSeconds, command.EndSeconds, video.DurationSeconds);
        var now = clock.GetUtcNow();
        var clip = await clips.FindAsync(video.Id, start, end, cancellationToken);
        var holders = clip is null ? [] : await highlights.GetByClipAsync(clip.Id, cancellationToken);
        if (holders.Any(h => h.IsOwnedBy(owner.UserId)))
            throw new ConflictException(ErrorCode.HighlightAlreadySaved);

        // Un recorte ocupa espacio del club desde que lo tiene alguien a quien se lo cubre el club: si para el club es nuevo,
        // tiene que caber (lo que ocupará, por lo que ocupa el vídeo por segundo). Los que cubre la licencia del jugador, no.
        var cover = allowance.NextCover;
        if (cover is not null && holders.All(h => h.CoveredByClubId is null))
        {
            var size = clip is { IsReady: true } ? clip.SizeBytes : Estimate(video, end - start);
            var room = await ClubVideoSpaceGuard.EnsureRoomAsync(club, size, gate, space, storageAlerts, unitOfWork, cancellationToken);
            await storageAlerts.SyncAsync(room.Club, room.SpaceAfter, cancellationToken);
        }

        if (clip is null)
        {
            clip = HighlightClip.Cut(video, start, end, now);
            clips.Add(clip);
        }
        else
        {
            clip.Retry();
        }

        var highlight = Highlight.Save(clip.Id, owner, command.Title, command.Kind, command.Origin, protagonists, cover, now);
        highlights.Add(highlight);

        if (command.SendToPlayers && staff && protagonists.Count > 0)
        {
            var coach = await Resolvers.CurrentCoachAsync(currentUser, coaches, cancellationToken);
            try
            {
                await sending.SendAsync(highlight, clip, squad, club, protagonists, coach.DisplayName, now, cancellationToken);
            }
            catch (ConflictException)
            {
                // No le llega a ninguno (sin cuenta o sin sitio): la jugada se guarda igual en la biblioteca del técnico.
            }
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        if (clip.Status == HighlightClipStatus.Pending) rendering.Wake();
        return await cards.OneAsync(highlight, cancellationToken);
    }

    private static long Estimate(MatchVideo video, decimal seconds) =>
        video.DurationSeconds is > 0 and var total
            ? Math.Max(1, (long)(video.SizeBytes / (decimal)total * seconds))
            : (long)(FallbackBytesPerSecond * seconds);
}

// Cambiar título, tipo y, en las del técnico, los protagonistas.
public sealed record UpdateHighlightCommand(Guid HighlightId, string Title, HighlightKind Kind, IReadOnlyList<Guid>? PlayerIds) : ICommand<HighlightDto>;

internal sealed class UpdateHighlightValidator : AbstractValidator<UpdateHighlightCommand>
{
    public UpdateHighlightValidator()
    {
        RuleFor(x => x.HighlightId).NotEmpty();
        RuleFor(x => x.Title).NotEmpty().MaximumLength(Highlight.MaxTitleLength);
        RuleFor(x => x.Kind).IsInEnum();
        RuleFor(x => x.PlayerIds).Must(p => p is null || p.Count <= Highlight.MaxPlayers)
            .WithCatalogMessage(ErrorCode.HighlightTooManyPlayers, Highlight.MaxPlayers);
    }
}

internal sealed class UpdateHighlightHandler(
    ICurrentUser currentUser,
    IHighlightStore highlights,
    IHighlightClipStore clips,
    ISquadStore squads,
    HighlightCards cards,
    IUnitOfWork unitOfWork,
    TimeProvider clock) : ICommandHandler<UpdateHighlightCommand, HighlightDto>
{
    public async Task<HighlightDto> Handle(UpdateHighlightCommand command, CancellationToken cancellationToken)
    {
        var highlight = await HighlightOwners.OwnedAsync(highlights, command.HighlightId, currentUser, cancellationToken);
        var now = clock.GetUtcNow();
        highlight.Describe(command.Title, command.Kind, now);

        if (command.PlayerIds is { } playerIds && highlight.OwnerCoachId is not null)
        {
            var clip = await clips.GetByIdAsync(highlight.ClipId, cancellationToken);
            var squad = clip is null ? null : await squads.GetByIdAsync(clip.SquadId, cancellationToken);
            if (squad is not null)
            {
                // Los que ya estaban siguen valiendo aunque hayan dejado la plantilla; los nuevos tienen que estar en activo.
                var kept = highlight.Players.Select(p => p.SquadPlayerId).Where(playerIds.Contains).ToList();
                var added = HighlightProtagonists.For(squad, currentUser, playerIds.Except(kept).ToList());
                highlight.SetPlayers(kept.Concat(added), now);
            }
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return await cards.OneAsync(highlight, cancellationToken);
    }
}

// Quitar una jugada de la biblioteca propia. A quien se la mandaron no se le quita la suya; el recorte se borra cuando ya
// no lo tiene nadie.
public sealed record DeleteHighlightCommand(Guid HighlightId) : ICommand<bool>;

internal sealed class DeleteHighlightValidator : AbstractValidator<DeleteHighlightCommand>
{
    public DeleteHighlightValidator() => RuleFor(x => x.HighlightId).NotEmpty();
}

internal sealed class DeleteHighlightHandler(
    ICurrentUser currentUser,
    IHighlightStore highlights,
    IHighlightClipStore clips,
    IVideoStorage storage,
    IUnitOfWork unitOfWork) : ICommandHandler<DeleteHighlightCommand, bool>
{
    public async Task<bool> Handle(DeleteHighlightCommand command, CancellationToken cancellationToken)
    {
        var highlight = await HighlightOwners.OwnedAsync(highlights, command.HighlightId, currentUser, cancellationToken);
        highlights.Remove(highlight);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        // Ya está quitada para quien la borra: lo que sigue es limpieza y, si falla, la hace el trabajo de recortes.
        try
        {
            if (await clips.GetByIdAsync(highlight.ClipId, cancellationToken) is { } clip
                && await HighlightClipRelease.ReleaseIfUnusedAsync(clip, highlights, clips, cancellationToken))
            {
                await unitOfWork.SaveChangesAsync(cancellationToken);
                await HighlightClipRelease.DeleteFileAsync(storage, clip.StorageKey);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Ver arriba.
        }
        return true;
    }
}

// Mandar una jugada propia a jugadores de la plantilla del vídeo: solo el cuerpo técnico vigente.
public sealed record SendHighlightCommand(Guid HighlightId, IReadOnlyList<Guid> SquadPlayerIds) : ICommand<HighlightSendResultDto>;

internal sealed class SendHighlightValidator : AbstractValidator<SendHighlightCommand>
{
    public SendHighlightValidator()
    {
        RuleFor(x => x.HighlightId).NotEmpty();
        RuleFor(x => x.SquadPlayerIds).NotEmpty().Must(p => p.Count <= 60);
    }
}

internal sealed class SendHighlightHandler(
    ICurrentUser currentUser,
    IHighlightStore highlights,
    IHighlightClipStore clips,
    ISquadStore squads,
    IClubStore clubs,
    ICoachStore coaches,
    HighlightSending sending,
    IUnitOfWork unitOfWork,
    TimeProvider clock) : ICommandHandler<SendHighlightCommand, HighlightSendResultDto>
{
    public async Task<HighlightSendResultDto> Handle(SendHighlightCommand command, CancellationToken cancellationToken)
    {
        var highlight = await HighlightOwners.OwnedAsync(highlights, command.HighlightId, currentUser, cancellationToken);
        var clip = await clips.GetByIdAsync(highlight.ClipId, cancellationToken)
            ?? throw new NotFoundException(ErrorCode.HighlightNotFound, command.HighlightId);
        var squad = await squads.GetByIdAsync(clip.SquadId, cancellationToken);
        if (highlight.OwnerCoachId is null || squad is null || !SquadAccess.IsStaff(squad, currentUser, clock))
            throw new ForbiddenException(ErrorCode.HighlightSendNotAllowed);
        if (clip.Status == HighlightClipStatus.Failed)
            throw new ConflictException(ErrorCode.HighlightNotSendable);

        var club = await clubs.GetByTeamAsync(squad.TeamId, cancellationToken)
            ?? throw new ForbiddenException(ErrorCode.HighlightSendNotAllowed);
        var coach = await Resolvers.CurrentCoachAsync(currentUser, coaches, cancellationToken);
        var result = await sending.SendAsync(highlight, clip, squad, club, command.SquadPlayerIds.ToHashSet(), coach.DisplayName,
            clock.GetUtcNow(), cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return result;
    }
}
