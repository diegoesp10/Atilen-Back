using System.ComponentModel;
using System.Text.Json;
using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Domain.Common.Errors;
using FluentValidation;

namespace Atilen.Application.Auth.Passkeys;

// La firma del dispositivo sobre el reto: si vale, se entra en su cuenta como con la contraseña (misma sesión renovable,
// mismo token). Una cuenta sin terminar de dar de alta, la del administrador o una firma que no cuadra no entran; con la
// cuenta bloqueada por intentos fallidos de contraseña, tampoco.
public sealed record CompletePasskeySignInCommand(
    [property: Description("El challengeId que dio POST /api/auth/passkeys/sign-in/options.")]
    string ChallengeId,
    [property: Description("Lo que devuelve navigator.credentials.get(), en JSON (PublicKeyCredential.toJSON()).")]
    JsonElement Credential,
    [property: Description("Mantener la sesión iniciada en este navegador, como en /login.")]
    bool RememberMe = true) : ICommand<AuthResponse>;

internal sealed class CompletePasskeySignInValidator : AbstractValidator<CompletePasskeySignInCommand>
{
    public CompletePasskeySignInValidator()
    {
        RuleFor(x => x.ChallengeId).ChallengeId();
        RuleFor(x => x.Credential).Credential();
    }
}

internal sealed class CompletePasskeySignInHandler(IPasskeys passkeys, IIdentityService identity, AccountSignIn signIn)
    : ICommandHandler<CompletePasskeySignInCommand, AuthResponse>
{
    public async Task<AuthResponse> Handle(CompletePasskeySignInCommand command, CancellationToken cancellationToken)
    {
        var userId = await passkeys.CompleteSignInAsync(command.ChallengeId, command.Credential.GetRawText(), cancellationToken)
            ?? throw new InvalidCredentialsException(ErrorCode.AuthPasskeyInvalid);

        var email = await identity.AllowPasswordlessSignInAsync(userId, cancellationToken)
            ?? throw new InvalidCredentialsException(ErrorCode.AuthPasskeyInvalid);

        return await signIn.OpenAsync(userId, email, command.RememberMe, cancellationToken);
    }
}
