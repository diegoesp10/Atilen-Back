using Atilen.Domain.Passes;
using Microsoft.Extensions.Logging;

namespace Atilen.Application.Passes;

// Pide el cobro a la pasarela y deja apuntado lo que conteste. Un fallo de conexión deja el cobro «pedido» (el trabajo de
// cobros lo reintenta con el mismo identificador, sin riesgo de pagar dos veces); un rechazo lo da por fallido y devuelve
// el importe al saldo con su movimiento.
internal static class PayoutDispatch
{
    public static async Task<bool?> SendAsync(
        ClubPayout payout, ClubPayoutAccount account, string clubName, IClubPayoutProvider provider, IPassTransactionStore transactions,
        DateTimeOffset now, ILogger logger, CancellationToken cancellationToken)
    {
        PayoutSendResult result;
        try
        {
            result = await provider.SendAsync(
                new PayoutOrder(payout.Id, account.ProviderAccountId, payout.AmountCents, payout.Currency, $"Atilen · pases de {clubName}"),
                cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "No se ha podido pedir el cobro {Payout} de {Club}: se reintentará", payout.Id, clubName);
            return null;
        }

        if (result.Accepted && result.Reference is { } reference)
        {
            payout.MarkSent(reference, result.ExpectedArrivalAt, now);
            return true;
        }

        Fail(payout, result.Error ?? "rechazado por la pasarela", clubName, transactions, now);
        return false;
    }

    public static void Fail(ClubPayout payout, string reason, string clubName, IPassTransactionStore transactions, DateTimeOffset now)
    {
        if (payout.MarkFailed(reason, now))
            transactions.Add(PassTransaction.ForReturnedPayout(payout, clubName, $"Cobro devuelto al saldo: {reason}", now));
    }
}
