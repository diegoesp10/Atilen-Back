using Atilen.Application.Abstractions.Messaging;

namespace Atilen.Application.Moderation;

public sealed record CheckCommentQuery(string? Text) : IQuery<CommentCheckDto>;

internal sealed class CheckCommentHandler(CommentModeration moderation) : IQueryHandler<CheckCommentQuery, CommentCheckDto>
{
    public async Task<CommentCheckDto> Handle(CheckCommentQuery query, CancellationToken cancellationToken)
    {
        var found = await moderation.FindAsync(query.Text, cancellationToken);
        return new CommentCheckDto(found.Count == 0, found, found.Count == 0 ? null : CommentModeration.Message(found));
    }
}
