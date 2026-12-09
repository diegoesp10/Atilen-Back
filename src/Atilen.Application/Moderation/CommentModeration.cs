using Atilen.Domain.Common.Errors;
using Atilen.Domain.Moderation;
using FluentValidation.Results;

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
