using System.ComponentModel;
using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Abstractions.Videos;
using Atilen.Application.Common;
using Atilen.Application.Highlights;
using Atilen.Application.Licensing;
using Atilen.Application.Moderation;
using Atilen.Application.Videos;
using Atilen.Domain.Clubs;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Highlights;
using Atilen.Domain.Matches;
using Atilen.Domain.Referees;
using Atilen.Domain.Squads;
using Atilen.Domain.Videos;
using FluentValidation;

namespace Atilen.Application.Referees;

// Jugadas adjuntas a las notas a los árbitros: un equipo enseña con el vídeo de su partido un acierto o un error del equipo
// arbitral. Se recortan como las jugadas destacadas (el mismo recorte y el mismo trabajo del servicio de vídeo) y se ven en
// público, como la nota: son la excepción a que un vídeo nunca es público, y la decide el equipo al guardar su nota.

public sealed record RefereeClipRequest(
    [property: Description("Vídeo de este partido subido por la plantilla del equipo que puntúa (GET /media/matches/{matchId}/videos).")]
    Guid VideoId,
    [property: Description("Segundo del vídeo en el que empieza la jugada, a la décima.")]
    decimal StartSeconds,
    [property: Description("Segundo en el que acaba: la jugada dura de 3 a 60 s.")]
    decimal EndSeconds,
    [property: Description("Right (el árbitro acertó) o Wrong (se equivocó).")]
    RefereeCallVerdict Verdict,
    [property: Description("La decisión: Foul, Penalty, Offside, Card, Goal, Handball u Other.")]
    RefereeCallKind Call,
    [property: Description("Minuto del partido (0-150), si se quiere decir.")]
    int? Minute = null,
    [property: Description("Opcional: qué se ve en la jugada (hasta 280 caracteres, sin palabras malsonantes ni insultos).")]
    string? Note = null);

public sealed record RefereeClipDto(
    [property: Description("Id de la jugada adjunta: GET /media/referee-clips/{id}/stream y …/poster (públicos).")]
    Guid Id,
    RefereeCallVerdict Verdict,
    RefereeCallKind Call,
    int? Minute,
    [property: Description("Null si no la explicó o si la administración retiró la jugada.")]
    string? Note,
    decimal DurationSeconds,
    [property: Description("Pending o Rendering mientras se recorta (unos segundos), Ready para verla, Failed si no se pudo preparar.")]
    HighlightClipStatus Status,
    [property: Description("Tiene portada (lista y sin retirar).")]
    bool HasPoster,
    [property: Description("Retirada por la administración por no respetar las normas: ni se ve ni se explica.")]
    bool Hidden);

internal sealed class RefereeClipRequestValidator : AbstractValidator<RefereeClipRequest>
{
    public RefereeClipRequestValidator(CommentModeration moderation)
    {
        RuleFor(x => x.VideoId).NotEmpty();
        RuleFor(x => x.Verdict).IsInEnum().WithCatalogMessage(ErrorCode.RefereeClipCallInvalid);
        RuleFor(x => x.Call).IsInEnum().WithCatalogMessage(ErrorCode.RefereeClipCallInvalid);
        RuleFor(x => x.Minute).InclusiveBetween(0, RefereeRatingClip.MaxMinute)
            .WithCatalogMessage(ErrorCode.RefereeClipMinuteRange, RefereeRatingClip.MaxMinute);
        RuleFor(x => x.EndSeconds).GreaterThan(x => x.StartSeconds).WithCatalogMessage(ErrorCode.HighlightRangeInvalid);
        RuleFor(x => x.Note).MaximumLength(RefereeRatingClip.MaxNoteLength).WithName("Explicación de la jugada");
        // Es pública y definitiva, como el comentario de la nota: la misma lista de palabras prohibidas.
        RuleFor(x => x.Note).CustomAsync(async (note, context, cancellationToken) =>
        {
            var found = await moderation.FindAsync(note, cancellationToken);
            if (found.Count > 0) context.AddFailure(CommentModeration.Failure(context.PropertyPath, found));
        });
    }
}

// Prepara los recortes de las jugadas que un equipo adjunta a su nota: solo del vídeo de ese partido que subió su plantilla.
// Un tramo ya recortado (por una jugada destacada o por otra nota) se reutiliza; lo que el club aún no tenía contado tiene
// que caber en su espacio de vídeo, como una jugada destacada que cubre el club. No guarda: va en el mismo guardado que la
// nota, así que si la nota no se guarda tampoco quedan recortes sueltos.
internal sealed class RefereeClipAttacher(
    IMatchVideoStore videos,
    IHighlightClipStore clips,
    IClubStore clubs,
    ILicenseGate gate,
    ClubVideoSpace space,
    VideoStorageAlerts storageAlerts,
    IUnitOfWork unitOfWork,
    TimeProvider clock)
{
    public async Task<IReadOnlyList<RefereeClipData>> PrepareAsync(
        Match match, Guid teamId, IReadOnlyList<RefereeClipRequest> requests, CancellationToken cancellationToken)
    {
        if (requests.Count == 0) return [];
        if (requests.Count > RefereeRating.MaxClips)
            throw new DomainException(ErrorCode.RefereeTooManyClips, RefereeRating.MaxClips);

        var segments = new List<(RefereeClipRequest Request, MatchVideo Video, decimal Start, decimal End, HighlightClip? Clip)>();
        long added = 0;
        foreach (var request in requests)
        {
            var video = await videos.GetByIdAsync(request.VideoId, cancellationToken);
            if (video is null || video.IsDeleted || video.MatchId != match.Id || video.TeamId != teamId)
                throw new ForbiddenException(ErrorCode.RefereeClipVideoInvalid);

            var (start, end) = HighlightClip.Range(request.StartSeconds, request.EndSeconds, video.DurationSeconds);
            if (segments.Any(t => t.Video.Id == video.Id && t.Start == start && t.End == end))
                throw new DomainException(ErrorCode.RefereeClipRepeated);

            var clip = await clips.FindAsync(video.Id, start, end, cancellationToken);
            if (clip is null || !await clips.CountsForClubAsync(clip.Id, cancellationToken))
                added += clip is { IsReady: true } ? clip.SizeBytes : HighlightClip.EstimateBytes(video, end - start);
            segments.Add((request, video, start, end, clip));
        }

        // Antes de crear ningún recorte: si no cabe, el aviso al club se guarda y la nota no.
        if (added > 0)
        {
            var club = await clubs.GetByTeamAsync(teamId, cancellationToken) ?? throw new ConflictException(ErrorCode.VideoClubRequired);
            var room = await ClubVideoSpaceGuard.EnsureRoomAsync(club, teamId, added, gate, space, storageAlerts, unitOfWork, cancellationToken);
            await storageAlerts.SyncAsync(room.Club, room.SpaceAfter, cancellationToken);
        }

        var now = clock.GetUtcNow();
        var result = new List<RefereeClipData>(segments.Count);
        foreach (var (request, video, start, end, existing) in segments)
        {
            var clip = existing;
            if (clip is null)
            {
                clip = HighlightClip.Cut(video, start, end, now);
                clips.Add(clip);
            }
            else
            {
                clip.Retry();
            }
            result.Add(new RefereeClipData(clip.Id, request.Verdict, request.Call, request.Minute, request.Note));
        }
        return result;
    }
}

// Añadir jugadas a una nota ya puesta: el vídeo del partido suele subirse días después de puntuar. Solo quien la puso (el
// club que la firmó o el mismo técnico, todavía en el cuerpo técnico), porque salen públicas a su nombre; se suman a las que
// llevaba sin pasar de 5 y son tan definitivas como ella. La nota y su comentario no cambian.
public sealed record AttachRefereeClipsCommand(
    Guid MatchId,
    Guid RefereeId,
    [property: Description("Las jugadas que se añaden: entre todas, la nota lleva como mucho 5.")]
    IReadOnlyList<RefereeClipRequest> Clips,
    [property: Description("Solo si el club tiene los dos equipos del partido: a la nota de cuál.")]
    Guid? TeamId = null,
    [property: Description("Tiene que ser true: las jugadas son definitivas y públicas, y se confirman antes de guardarlas.")]
    bool Confirmed = false) : ICommand<MatchOfficialsDto>;

internal sealed class AttachRefereeClipsValidator : AbstractValidator<AttachRefereeClipsCommand>
{
    public AttachRefereeClipsValidator(CommentModeration moderation)
    {
        RuleFor(x => x.MatchId).NotEmpty();
        RuleFor(x => x.RefereeId).NotEmpty();
        RuleFor(x => x.Clips).NotEmpty().WithName("Jugadas");
        RuleFor(x => x.Clips).Must(c => c is null || c.Count <= RefereeRating.MaxClips)
            .WithCatalogMessage(ErrorCode.RefereeTooManyClips, RefereeRating.MaxClips);
        RuleForEach(x => x.Clips).SetValidator(new RefereeClipRequestValidator(moderation));
        RuleFor(x => x.Confirmed).Equal(true).WithCatalogMessage(ErrorCode.RefereeRatingNotConfirmed);
    }
}

internal sealed class AttachRefereeClipsHandler(
    ICurrentUser currentUser,
    ILicenseGate licenses,
    IMatchStore matches,
    IClubStore clubs,
    ISquadStore squads,
    IRefereeStore referees,
    RefereeClipAttacher clipAttacher,
    MatchOfficialsBuilder builder,
    IUnitOfWork unitOfWork,
    TimeProvider clock) : ICommandHandler<AttachRefereeClipsCommand, MatchOfficialsDto>
{
    public async Task<MatchOfficialsDto> Handle(AttachRefereeClipsCommand command, CancellationToken cancellationToken)
    {
        await RefereeAccess.EnsureRaterAsync(currentUser, licenses, cancellationToken);
        var match = await matches.GetByIdAsync(command.MatchId, cancellationToken)
            ?? throw new NotFoundException(ErrorCode.MatchNotFound, command.MatchId);
        var teamId = await RefereeAccess.RaterTeamAsync(match, currentUser, clubs, squads, clock, command.TeamId, cancellationToken)
            ?? throw new ForbiddenException(ErrorCode.RefereeTeamNotInMatch);

        var rating = (await referees.GetRatingsByMatchesAsync([match.Id], cancellationToken))
            .FirstOrDefault(r => r.TeamId == teamId && r.RefereeId == command.RefereeId);
        if (rating is null || rating.NoVote)
            throw new ConflictException(ErrorCode.RefereeClipsNeedRating, (await referees.GetByIdAsync(command.RefereeId, cancellationToken))?.Name ?? "este árbitro");
        if (!rating.IsBy(currentUser.ClubId, currentUser.CoachId))
            throw new ForbiddenException(ErrorCode.RefereeClipsAuthorOnly, rating.RaterName);
        // Antes de recortar nada ni mirar el espacio del equipo: si no caben, no se prepara ninguna.
        if (command.Clips.Count > rating.ClipsLeft)
            throw new ConflictException(ErrorCode.RefereeClipsNoRoom, rating.Clips.Count, RefereeRating.MaxClips);

        var clips = await clipAttacher.PrepareAsync(match, teamId, command.Clips, cancellationToken);
        rating.AttachClips(clips, clock.GetUtcNow());
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return await builder.BuildAsync(match, teamId, cancellationToken);
    }
}

// Las jugadas de varias notas de una vez: sus recortes se piden juntos.
internal sealed class RefereeClipCards(IHighlightClipStore clips)
{
    public async Task<RefereeClipCatalog> ForAsync(IEnumerable<RefereeRating> ratings, CancellationToken cancellationToken)
    {
        var ids = ratings.SelectMany(r => r.Clips).Select(c => c.ClipId).Distinct().ToList();
        if (ids.Count == 0) return RefereeClipCatalog.Empty;
        return new RefereeClipCatalog((await clips.GetByIdsAsync(ids, cancellationToken)).ToDictionary(c => c.Id));
    }
}

internal sealed class RefereeClipCatalog(IReadOnlyDictionary<Guid, HighlightClip> clips)
{
    public static readonly RefereeClipCatalog Empty = new(new Dictionary<Guid, HighlightClip>());

    public IReadOnlyList<RefereeClipDto> Of(RefereeRating rating) =>
        rating.Clips.OrderBy(c => c.Position).Select(c => ToDto(c, clips.GetValueOrDefault(c.ClipId))).ToList();

    public HighlightClip? ClipOf(RefereeRatingClip clip) => clips.GetValueOrDefault(clip.ClipId);

    private static RefereeClipDto ToDto(RefereeRatingClip clip, HighlightClip? file) => new(
        clip.Id, clip.Verdict, clip.Call, clip.Minute, clip.Hidden ? null : clip.Note, file?.DurationSeconds ?? 0,
        file?.Status ?? HighlightClipStatus.Failed, !clip.Hidden && file is { IsReady: true }, clip.Hidden);
}

// Una jugada adjunta, para verla: la que no existe o está retirada, como si no existiera.
internal static class RefereeClipFiles
{
    public static async Task<(RefereeRatingClip Clip, HighlightClip File)> PublishedAsync(
        IRefereeStore referees, IHighlightClipStore clips, Guid ratingClipId, CancellationToken cancellationToken)
    {
        var rating = await referees.GetRatingByClipAsync(ratingClipId, cancellationToken);
        var clip = rating?.Clips.FirstOrDefault(c => c.Id == ratingClipId);
        if (clip is null || clip.Hidden)
            throw new NotFoundException(ErrorCode.RefereeClipNotFound, ratingClipId);

        var file = await clips.GetByIdAsync(clip.ClipId, cancellationToken);
        if (file is null || !file.IsReady)
            throw new ConflictException(ErrorCode.RefereeClipNotReady);
        return (clip, file);
    }
}

// Ver una jugada adjunta: pública como la nota, sin cuenta ni ticket. Un enlace firmado y corto al recorte.
public sealed record OpenRefereeClipStreamQuery(Guid RatingClipId) : IQuery<VideoStreamDto>;

internal sealed class OpenRefereeClipStreamHandler(IRefereeStore referees, IHighlightClipStore clips, IVideoStorage storage)
    : IQueryHandler<OpenRefereeClipStreamQuery, VideoStreamDto>
{
    private const string ContentType = "video/mp4";

    public async Task<VideoStreamDto> Handle(OpenRefereeClipStreamQuery query, CancellationToken cancellationToken)
    {
        var (clip, file) = await RefereeClipFiles.PublishedAsync(referees, clips, query.RatingClipId, cancellationToken);
        var fileName = $"arbitraje-{clip.Call.ToString().ToLowerInvariant()}-{clip.Id:N}.mp4";
        if (await storage.DirectLinkAsync(file.StorageKey!, new VideoLink(ContentType, null), cancellationToken) is { } link)
            return new VideoStreamDto(null, ContentType, fileName, file.SizeBytes, link);

        return new VideoStreamDto(await storage.OpenReadAsync(file.StorageKey!, cancellationToken), ContentType, fileName, file.SizeBytes);
    }
}

public sealed record GetRefereeClipPosterQuery(Guid RatingClipId) : IQuery<HighlightPosterDto>;

internal sealed class GetRefereeClipPosterHandler(IRefereeStore referees, IHighlightClipStore clips)
    : IQueryHandler<GetRefereeClipPosterQuery, HighlightPosterDto>
{
    public async Task<HighlightPosterDto> Handle(GetRefereeClipPosterQuery query, CancellationToken cancellationToken)
    {
        var (_, file) = await RefereeClipFiles.PublishedAsync(referees, clips, query.RatingClipId, cancellationToken);
        var poster = await clips.GetPosterAsync(file.Id, cancellationToken)
            ?? throw new NotFoundException(ErrorCode.RefereeClipNotFound, query.RatingClipId);
        return new HighlightPosterDto(poster.Content);
    }
}
