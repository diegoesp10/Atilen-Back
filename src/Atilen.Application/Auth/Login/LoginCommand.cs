using System.ComponentModel;
using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Application.Privacy.Deletion;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Privacy;
using FluentValidation;

namespace Atilen.Application.Auth.Login;

public sealed record LoginCommand(
    [property: Description("Email con el que te diste de alta.")]
    string Email,
    [property: Description("Contraseña.")]
    string Password,
    [property: Description("Mantener la sesión iniciada en este navegador (Jwt:RefreshDays sin usarla); false: se cierra al cerrar el navegador o tras Jwt:SessionHours sin usarla.")]
    bool RememberMe = true) : ICommand<AuthResponse>;

internal sealed class LoginValidator : AbstractValidator<LoginCommand>
{
    public LoginValidator()
    {
        RuleFor(x => x.Email).NotEmpty().EmailAddress();
        RuleFor(x => x.Password).NotEmpty().MaximumLength(PasswordPolicy.MaxLength);
    }
}

internal sealed class LoginHandler(
    IIdentityService identity,
    AccountStores stores,
    ITokenService tokens,
    IAuthSessions sessions,
    IAccountDeletionStore deletions) : ICommandHandler<LoginCommand, AuthResponse>
{
    public async Task<AuthResponse> Handle(LoginCommand command, CancellationToken cancellationToken)
    {
        var email = command.Email.Trim();

        var userId = await identity.ValidateCredentialsAsync(email, command.Password, cancellationToken)
            ?? throw new InvalidCredentialsException();

        // Con la baja pedida no se entra: el frontal ofrece cancelarla (con el mismo email y contraseña).
        if (await deletions.GetPendingAsync(userId, cancellationToken) is { } pending)
            throw new ConflictException(ErrorCode.PrivacyDeletionPending, AccountDeletionEmails.Day(pending.DueAt));

        var (type, profileId) = await AccountResolver.IdentifyAsync(userId, stores.Players, stores.Coaches, stores.Clubs, cancellationToken);
        var stamp = await identity.GetSessionStampAsync(userId, cancellationToken);
        var session = await sessions.OpenAsync(userId, command.RememberMe, cancellationToken);
        var token = tokens.CreateToken(userId, email, type, profileId, stamp, session.SessionId);
        var account = await AccountResolver.ForUserAsync(userId, stores, cancellationToken);

        return new AuthResponse(token.AccessToken, token.ExpiresAt, account, session.Refresh);
    }
}
