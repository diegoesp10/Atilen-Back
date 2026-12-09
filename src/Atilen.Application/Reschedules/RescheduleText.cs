using Atilen.Application.Moderation;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Reschedules;
using FluentValidation;

namespace Atilen.Application.Reschedules;

// Lo que se escribe al otro equipo: con límite y sin palabrotas ni insultos (tabla PalabrasProhibidas).
internal static class RescheduleText
{
    public static void Rules<T>(AbstractValidator<T> validator, System.Linq.Expressions.Expression<Func<T, string?>> text, string field, CommentModeration moderation)
    {
        validator.RuleFor(text).MaximumLength(MatchReschedule.MaxTextLength).WithName(field);
        validator.RuleFor(text).CustomAsync(async (value, context, cancellationToken) =>
        {
            var found = await moderation.FindAsync(value, cancellationToken);
            if (found.Count > 0) context.AddFailure(CommentModeration.Failure(field, found, ErrorCode.RescheduleTextNotAllowed));
        });
    }
}
