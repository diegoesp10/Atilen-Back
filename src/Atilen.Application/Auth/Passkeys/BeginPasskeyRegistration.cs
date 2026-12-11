using System.ComponentModel;
using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Domain.Clubs;
using Atilen.Domain.Coaches;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Players;
using FluentValidation;

namespace Atilen.Application.Auth.Passkeys;

// Primer paso para entrar con huella o cara en un dispositivo: con la contraseña de la cuenta (quien tenga la passkey entrará
// sin ella, así que una sesión que se dejó abierta no basta), el reto y las opciones para navigator.credentials.create().
public sealed record BeginPasskeyRegistrationCommand(
    [property: Description("Contraseña de la cuenta: dar de alta un dispositivo que entrará sin ella la pide antes.")]
    string Password) : ICommand<PasskeyOptionsDto>;

internal sealed class BeginPasskeyRegistrationValidator : AbstractValidator<BeginPasskeyRegistrationCommand>
{
    public BeginPasskeyRegistrationValidator() => RuleFor(x => x.Password).NotEmpty().MaximumLength(PasswordPolicy.MaxLength);
}

internal sealed class BeginPasskeyRegistrationHandler(
    ICurrentUser currentUser,
    IIdentityService identity,
    IPasskeys passkeys,
    IPlayerStore players,
    ICoachStore coaches,
    IClubStore clubs) : ICommandHandler<BeginPasskeyRegistrationCommand, PasskeyOptionsDto>
{
    public async Task<PasskeyOptionsDto> Handle(BeginPasskeyRegistrationCommand command, CancellationToken cancellationToken)
    {
        var userId = PasskeyAccess.AccountOf(currentUser);
        var email = await identity.ConfirmPasswordAsync(userId, command.Password, cancellationToken);

        if (await passkeys.CountAsync(userId, cancellationToken) >= PasskeyPolicy.MaxPerAccount)
            throw new ConflictException(ErrorCode.AuthPasskeyLimit, PasskeyPolicy.MaxPerAccount);

        // El nombre que enseña el dispositivo al elegir con qué cuenta entrar; el email va aparte.
        var displayName = await AccountResolver.DisplayNameAsync(userId, players, coaches, clubs, cancellationToken) ?? email;
        var ceremony = await passkeys.BeginRegistrationAsync(userId, email, displayName, cancellationToken);
        return ceremony.ToDto();
    }
}
