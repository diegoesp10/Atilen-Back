using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Domain.Common.Errors;
using FluentValidation;

namespace Atilen.Application.Auth.Passkeys;

public sealed record RenamePasskeyCommand(string Id, string? Name) : ICommand<PasskeyDto>;

internal sealed class RenamePasskeyValidator : AbstractValidator<RenamePasskeyCommand>
{
    public RenamePasskeyValidator() => RuleFor(x => x.Name).PasskeyName();
}

internal sealed class RenamePasskeyHandler(ICurrentUser currentUser, IPasskeys passkeys) : ICommandHandler<RenamePasskeyCommand, PasskeyDto>
{
    public async Task<PasskeyDto> Handle(RenamePasskeyCommand command, CancellationToken cancellationToken)
    {
        var userId = PasskeyAccess.AccountOf(currentUser);
        var renamed = await passkeys.RenameAsync(userId, command.Id, PasskeyPolicy.CleanName(command.Name), cancellationToken)
            ?? throw new NotFoundException(ErrorCode.AuthPasskeyNotFound);
        return renamed.ToDto();
    }
}
