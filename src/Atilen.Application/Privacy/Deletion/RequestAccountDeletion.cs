using System.ComponentModel;
using Atilen.Application.Abstractions.Email;
using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Audit;
using Atilen.Application.Auth;
using Atilen.Application.Common;
using Atilen.Application.Licensing;
using Atilen.Application.Passes;
using Atilen.Domain.Audit;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Licensing;
using Atilen.Domain.Passes;
using Atilen.Domain.Privacy;
using FluentValidation;

namespace Atilen.Application.Privacy.Deletion;

// «Darme de baja» (derecho de supresión, art. 17 del RGPD). Se confirma con la contraseña; desde ese momento la cuenta no
// se puede usar (los tokens pierden su valor y se cierran todas las sesiones) y se borra pasados 30 días, salvo que quien
// la pidió entre antes y la cancele. La renovación de la licencia se cancela sin devolución; un club con saldo de pases
// tiene que cobrarlo antes.
public sealed record RequestAccountDeletionCommand(
    [property: Description("Contraseña de la cuenta, para confirmar la baja.")]
    string Password) : ICommand<AccountDeletionDto>;

internal sealed class RequestAccountDeletionValidator : AbstractValidator<RequestAccountDeletionCommand>
{
    public RequestAccountDeletionValidator() => RuleFor(x => x.Password).NotEmpty().MaximumLength(PasswordPolicy.MaxLength);
}

internal sealed class RequestAccountDeletionHandler(
    ICurrentUser currentUser,
    IIdentityService identity,
    IAuthSessions sessions,
    IAccountDeletionStore deletions,
    ILicenseStore licenses,
    LicenseSubscriptions subscriptions,
    IPassTransactionStore transactions,
    IClubPayoutStore payouts,
    IEmailOutbox outbox,
    IAuditLog audit,
    IUnitOfWork unitOfWork,
    TimeProvider clock) : ICommandHandler<RequestAccountDeletionCommand, AccountDeletionDto>
{
    public async Task<AccountDeletionDto> Handle(RequestAccountDeletionCommand command, CancellationToken cancellationToken)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is not { } userId)
            throw new UnauthenticatedException();

        // El administrador no se da de baja: su cuenta sale de la configuración.
        if (currentUser.AccountType is null)
            throw new ForbiddenException(ErrorCode.AuthForbidden);

        var email = await identity.ConfirmPasswordAsync(userId, command.Password, cancellationToken);

        if (await deletions.GetPendingAsync(userId, cancellationToken) is { } pending)
            throw new ConflictException(ErrorCode.PrivacyDeletionPending, AccountDeletionEmails.Day(pending.DueAt));

        if (currentUser.ClubId is { } clubId)
            await EnsureNoMoneyPendingAsync(clubId, cancellationToken);

        // Antes que nada más: si la pasarela falla, la baja no se pide y la cuenta sigue como estaba.
        if (await LicenseOfAsync(cancellationToken) is { IsRenewing: true } license)
            await subscriptions.CancelRenewalAsync(license, cancellationToken);

        var now = clock.GetUtcNow();
        var deletion = AccountDeletion.Request(userId, currentUser.PlayerId, currentUser.CoachId, currentUser.ClubId, now);
        deletions.Add(deletion);
        await audit.RecordAsync(AuditAction.DeletionRequested, $"Baja pedida: la cuenta se borrará el {AccountDeletionEmails.Day(deletion.DueAt)}", cancellationToken: cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        // Con la baja ya guardada, ni la sesión que la pide ni ninguna otra pueden seguir: el login y la renovación de la
        // sesión también la miran.
        await identity.RevokeAccessAsync(userId, cancellationToken);
        await sessions.CloseAllAsync(userId, SessionsClosedBy.DeletionRequested, cancellationToken);
        outbox.Enqueue(AccountDeletionEmails.Requested(email, deletion.DueAt, outbox.WebLink(AccountDeletionEmails.LoginPath)));

        return new AccountDeletionDto(deletion.DueAt);
    }

    private async Task EnsureNoMoneyPendingAsync(Guid clubId, CancellationToken cancellationToken)
    {
        if ((await payouts.GetByClubAsync(clubId, cancellationToken)).Any(p => p.IsOpen))
            throw new ConflictException(ErrorCode.PrivacyDeletionPayoutOpen);

        var ledger = await transactions.GetByClubAsync(clubId, cancellationToken);
        var balance = ledger.Sum(t => t.ClubCents);
        if (balance > 0)
            throw new ConflictException(ErrorCode.PrivacyDeletionBalance, PassLedger.Money(balance, ledger[0].Currency));
    }

    private async Task<AccountLicense?> LicenseOfAsync(CancellationToken cancellationToken) =>
        currentUser.PlayerId is { } playerId ? await licenses.GetByPlayerAsync(playerId, cancellationToken)
        : currentUser.CoachId is { } coachId ? await licenses.GetByCoachAsync(coachId, cancellationToken)
        : currentUser.ClubId is { } clubId ? await licenses.GetByClubAsync(clubId, cancellationToken)
        : null;
}
