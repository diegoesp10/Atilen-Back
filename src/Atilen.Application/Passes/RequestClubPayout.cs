using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Audit;
using Atilen.Application.Common;
using Atilen.Domain.Audit;
using Atilen.Domain.Clubs;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Passes;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Atilen.Application.Passes;

public sealed record RequestClubPayoutCommand : ICommand<ClubPayoutsDto>;

// «Cobrar»: todo el saldo acumulado, de una vez, a la cuenta de cobro del club.
internal sealed class RequestClubPayoutHandler(
    ICurrentUser currentUser,
    IClubStore clubs,
    IClubPayoutAccountStore accounts,
    IClubPayoutStore payouts,
    IPassTransactionStore transactions,
    IClubPayoutProvider provider,
    IAuditLog audit,
    IOptions<PassOptions> options,
    IUnitOfWork unitOfWork,
    TimeProvider clock,
    ILogger<RequestClubPayoutHandler> logger) : ICommandHandler<RequestClubPayoutCommand, ClubPayoutsDto>
{
    public async Task<ClubPayoutsDto> Handle(RequestClubPayoutCommand command, CancellationToken cancellationToken)
    {
        var club = await Resolvers.CurrentClubAsync(currentUser, clubs, cancellationToken);
        var account = await accounts.GetByClubAsync(club.Id, cancellationToken)
            ?? throw new ConflictException(ErrorCode.PayoutAccountRequired);
        if (!account.CanReceivePayouts)
            throw new ConflictException(account.Status == PayoutAccountStatus.Restricted ? ErrorCode.PayoutAccountRestricted : ErrorCode.PayoutAccountPending);

        var settings = options.Value;
        var balance = (await transactions.GetByClubAsync(club.Id, cancellationToken)).Sum(t => t.ClubCents);
        if (balance < Math.Max(1, settings.MinPayoutCents))
            throw new ConflictException(ErrorCode.PayoutBelowMinimum,
                PassLedger.Money(settings.MinPayoutCents, settings.Currency), PassLedger.Money(Math.Max(0, balance), settings.Currency));

        var now = clock.GetUtcNow();
        var payout = ClubPayout.Request(account, balance, settings.Currency, currentUser.UserId, club.Name, automatic: false, now);
        payouts.Add(payout);
        transactions.Add(PassTransaction.ForPayout(payout, club.Name, PassLedger.PayoutDescription(payout)));
        await audit.RecordAsync(
            AuditAction.PayoutRequested, $"{PassLedger.PayoutDescription(payout)}: {PassLedger.Money(balance, settings.Currency)}", club.Id,
            $"Cobro {payout.Id}", cancellationToken);
        // La versión de la cuenta hace de cerrojo: si otro cobro del club se ha guardado mientras tanto, este no sale (409).
        await unitOfWork.SaveChangesAsync(cancellationToken);

        var sent = await PayoutDispatch.SendAsync(payout, account, club.Name, provider, transactions, now, logger, CancellationToken.None);
        await unitOfWork.SaveChangesAsync(CancellationToken.None);

        if (sent == false)
            throw new ConflictException(ErrorCode.PayoutRejected, payout.FailureReason ?? "rechazado");

        return await ClubPayoutsView.BuildAsync(club, accounts, payouts, transactions, provider, settings, cancellationToken);
    }
}
