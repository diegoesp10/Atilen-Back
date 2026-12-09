using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Domain.Clubs;
using Atilen.Domain.Common;
using Atilen.Domain.Passes;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Atilen.Application.Passes;

public sealed record SettlePayoutsCommand : ICommand<PayoutsSettled>;

public sealed record PayoutsSettled(int Sent, int Paid, int Failed, int Automatic, int AccountsUpdated);

// Trabajo de cobros: reintenta los que se quedaron sin pedir, pregunta por los que van de camino, manda solo el saldo que
// lleva demasiado tiempo sin cobrarse y pone al día las cuentas que la pasarela aún revisaba.
internal sealed class SettlePayoutsHandler(
    IClubStore clubs,
    IClubPayoutAccountStore accounts,
    IClubPayoutStore payouts,
    IPassTransactionStore transactions,
    IClubPayoutProvider provider,
    IOptions<PassOptions> options,
    IUnitOfWork unitOfWork,
    TimeProvider clock,
    ILogger<SettlePayoutsHandler> logger) : ICommandHandler<SettlePayoutsCommand, PayoutsSettled>
{
    // Un cobro recién pedido lo está mandando su propia petición: el trabajo solo recoge los que llevan un rato parados.
    private static readonly TimeSpan StuckAfter = TimeSpan.FromMinutes(2);

    public async Task<PayoutsSettled> Handle(SettlePayoutsCommand command, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        var now = clock.GetUtcNow();
        var accountList = await accounts.GetAllAsync(cancellationToken);
        var byClub = accountList.ToDictionary(a => a.ClubId);
        var names = (await clubs.GetByIdsAsync(byClub.Keys, cancellationToken)).ToDictionary(c => c.Id, c => c.Name);
        string NameOf(Guid clubId) => names.GetValueOrDefault(clubId) ?? "Club";

        var updated = 0;
        foreach (var account in accountList.Where(a => !a.CanReceivePayouts))
        {
            var state = await provider.GetAccountAsync(account.ProviderAccountId, cancellationToken);
            if (account.Update(state.Status, state.BankLast4, now)) updated++;
        }

        int sent = 0, paid = 0, failed = 0;
        var open = await payouts.GetOpenAsync(cancellationToken);
        foreach (var payout in open)
        {
            if (!byClub.TryGetValue(payout.ClubId, out var account)) continue;

            if (payout.Status == ClubPayoutStatus.Requested)
            {
                if (now - payout.RequestedAt < StuckAfter) continue;
                var result = await PayoutDispatch.SendAsync(payout, account, NameOf(payout.ClubId), provider, transactions, now, logger, cancellationToken);
                if (result == true) sent++;
                else if (result == false) failed++;
                continue;
            }

            var progress = await provider.GetPayoutAsync(account.ProviderAccountId, payout.ProviderReference!, payout.ExpectedArrivalAt, cancellationToken);
            if (progress.Progress == PayoutProgress.Paid)
            {
                payout.MarkPaid(now);
                paid++;
            }
            else if (progress.Progress == PayoutProgress.Failed)
            {
                PayoutDispatch.Fail(payout, progress.FailureReason ?? "devuelto por el banco", NameOf(payout.ClubId), transactions, now);
                failed++;
            }
        }
        await unitOfWork.SaveChangesAsync(cancellationToken);

        var automatic = 0;
        var busy = open.Where(p => p.IsOpen).Select(p => p.ClubId).ToHashSet();
        var balances = await transactions.GetBalancesAsync(cancellationToken);
        foreach (var account in accountList.Where(a => a.CanReceivePayouts && !busy.Contains(a.ClubId)))
        {
            if (balances.GetValueOrDefault(account.ClubId) <= 0) continue;

            var ledger = PassLedger.Ordered(await transactions.GetByClubAsync(account.ClubId, cancellationToken));
            if (PassLedger.UnpaidSince(ledger) is not { } since || since.AddDays(settings.AutoPayoutDays) > now) continue;

            var balance = ledger.Sum(t => t.ClubCents);
            var clubName = NameOf(account.ClubId);
            var payout = ClubPayout.Request(account, balance, settings.Currency, null, PassLedger.AutomaticRequester, automatic: true, now);
            payouts.Add(payout);
            transactions.Add(PassTransaction.ForPayout(payout, clubName, PassLedger.PayoutDescription(payout)));
            try
            {
                await unitOfWork.SaveChangesAsync(cancellationToken);
            }
            catch (ConflictException)
            {
                // El club ha pedido su cobro justo ahora: ya está cobrando, no hace falta mandarlo solo.
                logger.LogInformation("Cobro automático de {Club} descartado: el club acaba de pedir el suyo", clubName);
                break;
            }

            await PayoutDispatch.SendAsync(payout, account, clubName, provider, transactions, now, logger, cancellationToken);
            await unitOfWork.SaveChangesAsync(CancellationToken.None);
            automatic++;
        }

        return new PayoutsSettled(sent, paid, failed, automatic, updated);
    }
}
