using System.ComponentModel;
using FluentValidation;
using FluentValidation.Results;
using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Application.Referees;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Highlights;
using Atilen.Domain.Matches;
using Atilen.Domain.Moderation;
using Atilen.Domain.Referees;
using Atilen.Domain.Teams;

namespace Atilen.Application.Moderation;

// Revisa un texto contra la tabla PalabrasProhibidas (de caché): lo usan el guardado de las notas y su comprobación previa.
public sealed class CommentModeration(IForbiddenWordStore words)
{
    public async Task<IReadOnlyList<string>> FindAsync(string? text, CancellationToken cancellationToken) =>
        string.IsNullOrWhiteSpace(text) ? [] : ProfanityFilter.Find(text, await words.GetTermsAsync(cancellationToken));

    public static string Message(IReadOnlyList<string> found) =>
        ErrorCatalog.Format(ErrorCode.RefereeCommentNotAllowed, Quote(found));

    public static ValidationFailure Failure(string field, IReadOnlyList<string> found) =>
        Failure(field, found, ErrorCode.RefereeCommentNotAllowed);

    // Con el código (y el texto) de lo que se está escribiendo: el comentario a un árbitro, un mensaje a otro equipo...
    public static ValidationFailure Failure(string field, IReadOnlyList<string> found, string code)
    {
        var args = new object[] { Quote(found) };
        return new ValidationFailure(field, ErrorCatalog.Format(code, args))
        {
            ErrorCode = code,
            CustomState = args,
        };
    }

    private static string Quote(IReadOnlyList<string> found) => string.Join(", ", found.Select(f => $"«{f}»"));
}

public sealed record CommentCheckDto(
    [property: Description("true si el texto se puede publicar.")]
    bool Allowed,
    [property: Description("Palabras o expresiones prohibidas que aparecen (como están en la lista).")]
    IReadOnlyList<string> Terms,
    [property: Description("El motivo, si no se puede publicar.")]
    string? Message);

public sealed record CheckCommentQuery(string? Text) : IQuery<CommentCheckDto>;

internal sealed class CheckCommentHandler(CommentModeration moderation) : IQueryHandler<CheckCommentQuery, CommentCheckDto>
{
    public async Task<CommentCheckDto> Handle(CheckCommentQuery query, CancellationToken cancellationToken)
    {
        var found = await moderation.FindAsync(query.Text, cancellationToken);
        return new CommentCheckDto(found.Count == 0, found, found.Count == 0 ? null : CommentModeration.Message(found));
    }
}

// --- Administración: comentarios de las notas a los árbitros ---

public enum CommentFilter
{
    All = 1,
    Flagged = 2,
    Hidden = 3,
    Visible = 4,
}

public sealed record RefereeCommentAdminDto(
    Guid RatingId,
    Guid RefereeId,
    string RefereeName,
    Guid MatchId,
    DateTimeOffset KickoffAt,
    string HomeTeamName,
    string AwayTeamName,
    [property: Description("Equipo que puso la nota.")]
    string TeamName,
    RefereeRaterDto RatedBy,
    OfficialRole Role,
    int? Score,
    [property: Description("El comentario completo, también si está oculto.")]
    string Comment,
    [property: Description("Retirado por la administración: la nota se publica, el comentario no.")]
    bool Hidden,
    DateTimeOffset? HiddenAt,
    [property: Description("Palabras o expresiones de la lista actual que contiene (puede ser anterior a ellas).")]
    IReadOnlyList<string> FlaggedTerms,
    DateTimeOffset RatedAt);

public sealed record RefereeCommentsDto(
    int Total,
    int Flagged,
    int Hidden,
    [property: Description("Los comentarios del filtro, del más reciente al más antiguo.")]
    IReadOnlyList<RefereeCommentAdminDto> Comments);

public sealed record ListRefereeCommentsQuery(CommentFilter? Filter = null, string? Search = null) : IQuery<RefereeCommentsDto>;

public sealed record SetRefereeCommentHiddenCommand(Guid RatingId, bool Hidden) : ICommand<RefereeCommentAdminDto>;

// Lo que la moderación enseña de cada nota: el árbitro, el partido y los equipos, pedidos juntos para todas.
internal sealed record RatingRowContext(
    IReadOnlyDictionary<Guid, Referee> People, IReadOnlyDictionary<Guid, Match> Matches, IReadOnlyDictionary<Guid, Team> Teams)
{
    public static async Task<RatingRowContext> LoadAsync(
        IReadOnlyList<RefereeRating> ratings, IRefereeStore referees, IMatchStore matches, ITeamStore teams, CancellationToken cancellationToken)
    {
        var people = (await referees.GetByIdsAsync(ratings.Select(r => r.RefereeId), cancellationToken)).ToDictionary(r => r.Id);
        var matchMap = (await matches.GetByIdsAsync(ratings.Select(r => r.MatchId).Distinct(), cancellationToken)).ToDictionary(m => m.Id);
        var teamIds = matchMap.Values.SelectMany(m => new[] { m.HomeTeamId, m.AwayTeamId }).Concat(ratings.Select(r => r.TeamId)).Distinct();
        var teamMap = (await teams.GetByIdsAsync(teamIds, cancellationToken)).ToDictionary(t => t.Id);
        return new RatingRowContext(people, matchMap, teamMap);
    }

    public string Team(Guid id) => Teams.GetValueOrDefault(id)?.Name ?? "Equipo";

    public string RefereeName(RefereeRating rating) => People.GetValueOrDefault(rating.RefereeId)?.Name ?? "Árbitro";

    public (DateTimeOffset KickoffAt, string Home, string Away) Fixture(RefereeRating rating) =>
        Matches.GetValueOrDefault(rating.MatchId) is { } match
            ? (match.KickoffAt, Team(match.HomeTeamId), Team(match.AwayTeamId))
            : (rating.CreatedAt, "Local", "Visitante");
}

internal static class RefereeCommentRows
{
    public const int Max = 500;

    public static async Task<IReadOnlyList<RefereeCommentAdminDto>> BuildAsync(
        IReadOnlyList<RefereeRating> ratings, IRefereeStore referees, IMatchStore matches, ITeamStore teams, IReadOnlyList<string> terms,
        CancellationToken cancellationToken)
    {
        var context = await RatingRowContext.LoadAsync(ratings, referees, matches, teams, cancellationToken);
        return ratings
            .Select(r =>
            {
                var (kickoffAt, home, away) = context.Fixture(r);
                return new RefereeCommentAdminDto(
                    r.Id, r.RefereeId, context.RefereeName(r), r.MatchId, kickoffAt, home, away, context.Team(r.TeamId),
                    RefereeAccess.Rater(r), r.Role, r.Score, r.Comment ?? string.Empty, r.CommentHidden, r.CommentHiddenAt,
                    ProfanityFilter.Find(r.Comment, terms), r.CreatedAt);
            })
            .ToList();
    }
}

internal sealed class ListRefereeCommentsHandler(
    IRefereeStore referees, IMatchStore matches, ITeamStore teams, IForbiddenWordStore words) : IQueryHandler<ListRefereeCommentsQuery, RefereeCommentsDto>
{
    public async Task<RefereeCommentsDto> Handle(ListRefereeCommentsQuery query, CancellationToken cancellationToken)
    {
        var ratings = await referees.GetCommentedRatingsAsync(RefereeCommentRows.Max, cancellationToken);
        var rows = await RefereeCommentRows.BuildAsync(ratings, referees, matches, teams, await words.GetTermsAsync(cancellationToken), cancellationToken);

        var search = NameNormalizer.Normalize(query.Search);
        var shown = rows
            .Where(r => query.Filter switch
            {
                CommentFilter.Flagged => r.FlaggedTerms.Count > 0,
                CommentFilter.Hidden => r.Hidden,
                CommentFilter.Visible => !r.Hidden,
                _ => true,
            })
            .Where(r => search.Length == 0
                || new[] { r.Comment, r.RefereeName, r.TeamName, r.RatedBy.Name }.Any(text => NameNormalizer.Normalize(text).Contains(search, StringComparison.Ordinal)))
            .ToList();
        return new RefereeCommentsDto(rows.Count, rows.Count(r => r.FlaggedTerms.Count > 0), rows.Count(r => r.Hidden), shown);
    }
}

internal sealed class SetRefereeCommentHiddenHandler(
    ICurrentUser currentUser,
    IRefereeStore referees,
    IMatchStore matches,
    ITeamStore teams,
    IForbiddenWordStore words,
    IUnitOfWork unitOfWork,
    TimeProvider clock) : ICommandHandler<SetRefereeCommentHiddenCommand, RefereeCommentAdminDto>
{
    public async Task<RefereeCommentAdminDto> Handle(SetRefereeCommentHiddenCommand command, CancellationToken cancellationToken)
    {
        var rating = await referees.GetRatingByIdAsync(command.RatingId, cancellationToken)
            ?? throw new NotFoundException(ErrorCode.RefereeRatingNotFound, command.RatingId);
        if (command.Hidden) rating.HideComment(currentUser.UserId, clock.GetUtcNow());
        else rating.ShowComment();
        await unitOfWork.SaveChangesAsync(cancellationToken);

        var rows = await RefereeCommentRows.BuildAsync([rating], referees, matches, teams, await words.GetTermsAsync(cancellationToken), cancellationToken);
        return rows[0];
    }
}

// --- Administración: jugadas adjuntas a las notas a los árbitros ---

public sealed record RefereeClipAdminDto(
    [property: Description("Id de la jugada adjunta (el de GET /media/referee-clips/{id}/stream).")]
    Guid ClipId,
    Guid RatingId,
    Guid RefereeId,
    string RefereeName,
    Guid MatchId,
    DateTimeOffset KickoffAt,
    string HomeTeamName,
    string AwayTeamName,
    [property: Description("Equipo que puso la nota y adjuntó la jugada.")]
    string TeamName,
    RefereeRaterDto RatedBy,
    OfficialRole Role,
    int? Score,
    RefereeCallVerdict Verdict,
    RefereeCallKind Call,
    int? Minute,
    [property: Description("La explicación completa, también si la jugada está retirada.")]
    string? Note,
    decimal DurationSeconds,
    HighlightClipStatus Status,
    [property: Description("Retirada por la administración: la nota sigue, la jugada no se enseña (tampoco aquí se puede ver).")]
    bool Hidden,
    DateTimeOffset? HiddenAt,
    [property: Description("Palabras o expresiones de la lista actual que contiene la explicación.")]
    IReadOnlyList<string> FlaggedTerms,
    DateTimeOffset RatedAt);

public sealed record RefereeClipsAdminDto(
    int Total,
    int Flagged,
    int Hidden,
    [property: Description("Las jugadas del filtro, de la nota más reciente a la más antigua.")]
    IReadOnlyList<RefereeClipAdminDto> Clips);

public sealed record ListRefereeClipsQuery(CommentFilter? Filter = null, string? Search = null) : IQuery<RefereeClipsAdminDto>;

public sealed record SetRefereeClipHiddenCommand(Guid ClipId, bool Hidden) : ICommand<RefereeClipAdminDto>;

internal static class RefereeClipRows
{
    public const int MaxRatings = 300;

    public static async Task<IReadOnlyList<RefereeClipAdminDto>> BuildAsync(
        IReadOnlyList<RefereeRating> ratings, IRefereeStore referees, IMatchStore matches, ITeamStore teams, RefereeClipCards clipCards,
        IReadOnlyList<string> terms, CancellationToken cancellationToken)
    {
        var context = await RatingRowContext.LoadAsync(ratings, referees, matches, teams, cancellationToken);
        var files = await clipCards.ForAsync(ratings, cancellationToken);
        return ratings
            .SelectMany(r => r.Clips.OrderBy(c => c.Position).Select(c => (Rating: r, Clip: c)))
            .Select(x =>
            {
                var (rating, clip) = x;
                var (kickoffAt, home, away) = context.Fixture(rating);
                var file = files.ClipOf(clip);
                return new RefereeClipAdminDto(
                    clip.Id, rating.Id, rating.RefereeId, context.RefereeName(rating), rating.MatchId, kickoffAt, home, away, context.Team(rating.TeamId),
                    RefereeAccess.Rater(rating), rating.Role, rating.Score, clip.Verdict, clip.Call, clip.Minute, clip.Note,
                    file?.DurationSeconds ?? 0, file?.Status ?? HighlightClipStatus.Failed, clip.Hidden, clip.HiddenAt,
                    ProfanityFilter.Find(clip.Note, terms), rating.CreatedAt);
            })
            .ToList();
    }
}

internal sealed class ListRefereeClipsHandler(
    IRefereeStore referees, IMatchStore matches, ITeamStore teams, RefereeClipCards clipCards, IForbiddenWordStore words)
    : IQueryHandler<ListRefereeClipsQuery, RefereeClipsAdminDto>
{
    public async Task<RefereeClipsAdminDto> Handle(ListRefereeClipsQuery query, CancellationToken cancellationToken)
    {
        var ratings = await referees.GetRatingsWithClipsAsync(RefereeClipRows.MaxRatings, cancellationToken);
        var rows = await RefereeClipRows.BuildAsync(ratings, referees, matches, teams, clipCards, await words.GetTermsAsync(cancellationToken), cancellationToken);

        var search = NameNormalizer.Normalize(query.Search);
        var shown = rows
            .Where(r => query.Filter switch
            {
                CommentFilter.Flagged => r.FlaggedTerms.Count > 0,
                CommentFilter.Hidden => r.Hidden,
                CommentFilter.Visible => !r.Hidden,
                _ => true,
            })
            .Where(r => search.Length == 0
                || new[] { r.Note ?? string.Empty, r.RefereeName, r.TeamName, r.RatedBy.Name }.Any(text => NameNormalizer.Normalize(text).Contains(search, StringComparison.Ordinal)))
            .ToList();
        return new RefereeClipsAdminDto(rows.Count, rows.Count(r => r.FlaggedTerms.Count > 0), rows.Count(r => r.Hidden), shown);
    }
}

internal sealed class SetRefereeClipHiddenHandler(
    ICurrentUser currentUser,
    IRefereeStore referees,
    IMatchStore matches,
    ITeamStore teams,
    RefereeClipCards clipCards,
    IForbiddenWordStore words,
    IUnitOfWork unitOfWork,
    TimeProvider clock) : ICommandHandler<SetRefereeClipHiddenCommand, RefereeClipAdminDto>
{
    public async Task<RefereeClipAdminDto> Handle(SetRefereeClipHiddenCommand command, CancellationToken cancellationToken)
    {
        var rating = await referees.GetRatingByClipAsync(command.ClipId, cancellationToken)
            ?? throw new NotFoundException(ErrorCode.RefereeClipNotFound, command.ClipId);
        if (command.Hidden) rating.HideClip(command.ClipId, currentUser.UserId, clock.GetUtcNow());
        else rating.ShowClip(command.ClipId);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        var rows = await RefereeClipRows.BuildAsync([rating], referees, matches, teams, clipCards, await words.GetTermsAsync(cancellationToken), cancellationToken);
        return rows.First(r => r.ClipId == command.ClipId);
    }
}

// --- Administración: la tabla PalabrasProhibidas ---

public sealed record ForbiddenWordDto(
    [property: Description("Como se compara: minúsculas, sin tildes salvo la ñ.")]
    string Term,
    ForbiddenWordKind Kind,
    DateTimeOffset CreatedAt);

public sealed record ForbiddenWordsDto(int Total, IReadOnlyList<ForbiddenWordDto> Words);

public sealed record ListForbiddenWordsQuery : IQuery<ForbiddenWordsDto>;

public sealed record AddForbiddenWordCommand(
    [property: Description("Palabra o expresión; se guarda en minúsculas y sin tildes (salvo la ñ).")]
    string Term,
    ForbiddenWordKind Kind) : ICommand<ForbiddenWordsDto>;

public sealed record RemoveForbiddenWordCommand(string Term) : ICommand<ForbiddenWordsDto>;

internal sealed class AddForbiddenWordValidator : AbstractValidator<AddForbiddenWordCommand>
{
    public AddForbiddenWordValidator()
    {
        RuleFor(x => x.Term).NotEmpty().MaximumLength(ForbiddenWord.MaxLength * 2).WithName("Palabra");
        RuleFor(x => x.Kind).IsInEnum();
    }
}

internal static class ForbiddenWordList
{
    public static async Task<ForbiddenWordsDto> LoadAsync(IForbiddenWordStore words, CancellationToken cancellationToken)
    {
        var all = await words.GetAllAsync(cancellationToken);
        return new ForbiddenWordsDto(all.Count, all.Select(w => new ForbiddenWordDto(w.Term, w.Kind, w.CreatedAt)).ToList());
    }
}

internal sealed class ListForbiddenWordsHandler(IForbiddenWordStore words) : IQueryHandler<ListForbiddenWordsQuery, ForbiddenWordsDto>
{
    public Task<ForbiddenWordsDto> Handle(ListForbiddenWordsQuery query, CancellationToken cancellationToken) =>
        ForbiddenWordList.LoadAsync(words, cancellationToken);
}

internal sealed class AddForbiddenWordHandler(IForbiddenWordStore words, IUnitOfWork unitOfWork, TimeProvider clock)
    : ICommandHandler<AddForbiddenWordCommand, ForbiddenWordsDto>
{
    public async Task<ForbiddenWordsDto> Handle(AddForbiddenWordCommand command, CancellationToken cancellationToken)
    {
        var word = ForbiddenWord.Create(command.Term, command.Kind, clock.GetUtcNow());
        if (await words.GetAsync(word.Term, cancellationToken) is not null) throw new ConflictException(ErrorCode.ForbiddenWordExists, word.Term);

        words.Add(word);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        words.ForgetTerms();
        return await ForbiddenWordList.LoadAsync(words, cancellationToken);
    }
}

internal sealed class RemoveForbiddenWordHandler(IForbiddenWordStore words, IUnitOfWork unitOfWork)
    : ICommandHandler<RemoveForbiddenWordCommand, ForbiddenWordsDto>
{
    public async Task<ForbiddenWordsDto> Handle(RemoveForbiddenWordCommand command, CancellationToken cancellationToken)
    {
        var term = ProfanityFilter.Normalize(command.Term);
        var word = await words.GetAsync(term, cancellationToken) ?? throw new NotFoundException(ErrorCode.ForbiddenWordNotFound, term);

        words.Remove(word);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        words.ForgetTerms();
        return await ForbiddenWordList.LoadAsync(words, cancellationToken);
    }
}
