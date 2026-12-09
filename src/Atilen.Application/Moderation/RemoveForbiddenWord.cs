using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Moderation;

namespace Atilen.Application.Moderation;

public sealed record RemoveForbiddenWordCommand(string Term) : ICommand<ForbiddenWordsDto>;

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
