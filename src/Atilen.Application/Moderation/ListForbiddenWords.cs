using Atilen.Application.Abstractions.Messaging;
using Atilen.Domain.Moderation;

namespace Atilen.Application.Moderation;

public sealed record ListForbiddenWordsQuery : IQuery<ForbiddenWordsDto>;

internal sealed class ListForbiddenWordsHandler(IForbiddenWordStore words) : IQueryHandler<ListForbiddenWordsQuery, ForbiddenWordsDto>
{
    public Task<ForbiddenWordsDto> Handle(ListForbiddenWordsQuery query, CancellationToken cancellationToken) =>
        ForbiddenWordList.LoadAsync(words, cancellationToken);
}
