using System.ComponentModel;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Moderation;
using FluentValidation;

namespace Atilen.Application.Moderation;

public sealed record AddForbiddenWordCommand(
    [property: Description("Palabra o expresión; se guarda en minúsculas y sin tildes (salvo la ñ).")]
    string Term,
    ForbiddenWordKind Kind) : ICommand<ForbiddenWordsDto>;

internal sealed class AddForbiddenWordValidator : AbstractValidator<AddForbiddenWordCommand>
{
    public AddForbiddenWordValidator()
    {
        RuleFor(x => x.Term).NotEmpty().MaximumLength(ForbiddenWord.MaxLength * 2).WithName("Palabra");
        RuleFor(x => x.Kind).IsInEnum();
    }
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
