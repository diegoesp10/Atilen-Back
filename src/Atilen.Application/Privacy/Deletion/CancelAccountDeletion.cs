using System.ComponentModel;
using Atilen.Application.Abstractions.Email;
using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Audit;
using Atilen.Application.Auth;
using Atilen.Application.Common;
using Atilen.Domain.Audit;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Privacy;
using FluentValidation;

namespace Atilen.Application.Privacy.Deletion;

// Cancelar la baja antes de que se cumpla: sin sesión (la cuenta no puede entrar mientras está pendiente), con el email y
// la contraseña, como al entrar. La cuenta vuelve a estar como antes y entra con una sesión nueva; la renovación de la
// licencia, cancelada al pedir la baja, no se reanuda sola.
public sealed record CancelAccountDeletionCommand(
    [property: Description("Email de la cuenta.")]
    string Email,
    [property: Description("Contraseña.")]
    string Password,
    [property: Description("Mantener la sesión iniciada en este navegador, como al entrar.")]
    bool RememberMe = true) : ICommand<AuthResponse>;

internal sealed class CancelAccountDeletionValidator : AbstractValidator<CancelAccountDeletionCommand>
{
    public CancelAccountDeletionValidator()
    {
        RuleFor(x => x.Email).NotEmpty().EmailAddress();
        RuleFor(x => x.Password).NotEmpty().MaximumLength(PasswordPolicy.MaxLength);
    }
}

internal sealed class CancelAccountDeletionHandler(
    IIdentityService identity,
    IAccountDeletionStore deletions,
    AccountStores stores,
    ITokenService tokens,
    IAuthSessions sessions,
    IEmailOutbox outbox,
    IAuditLog audit,
    IUnitOfWork unitOfWork,
    TimeProvider clock) : ICommandHandler<CancelAccountDeletionCommand, AuthResponse>
{
    public async Task<AuthResponse> Handle(CancelAccountDeletionCommand command, CancellationToken cancellationToken)
    {
        var email = command.Email.Trim();
        var userId = await identity.ValidateCredentialsAsync(email, command.Password, cancellationToken)
            ?? throw new InvalidCredentialsException();

        var deletion = await deletions.GetPendingAsync(userId, cancellationToken)
            ?? throw new ConflictException(ErrorCode.PrivacyNoDeletionPending);
        deletion.Cancel(clock.GetUtcNow());
        await audit.RecordForAccountAsync(userId, AuditAction.DeletionCancelled, "Baja cancelada antes de cumplirse el plazo", cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        outbox.Enqueue(AccountDeletionEmails.Cancelled(email));

        var (type, profileId) = await AccountResolver.IdentifyAsync(userId, stores.Players, stores.Coaches, stores.Clubs, cancellationToken);
        var stamp = await identity.GetSessionStampAsync(userId, cancellationToken);
        var session = await sessions.OpenAsync(userId, command.RememberMe, cancellationToken);
        var token = tokens.CreateToken(userId, email, type, profileId, stamp, session.SessionId);
        var account = await AccountResolver.ForUserAsync(userId, stores, cancellationToken);
        return new AuthResponse(token.AccessToken, token.ExpiresAt, account, session.Refresh);
    }
}
