using Atilen.Domain.Passes;

namespace Atilen.Application.Passes;

public sealed record PayoutOnboardingLink(string AccountId, string Url);

public sealed record PayoutAccountState(PayoutAccountStatus Status, string? BankLast4);

public sealed record PayoutOrder(Guid PayoutId, string AccountId, int AmountCents, string Currency, string Description);

public sealed record PayoutSendResult(bool Accepted, string? Reference, DateTimeOffset? ExpectedArrivalAt, string? Error)
{
    public static PayoutSendResult Sent(string reference, DateTimeOffset? expectedArrivalAt) => new(true, reference, expectedArrivalAt, null);

    public static PayoutSendResult Rejected(string error) => new(false, null, null, error);
}

public enum PayoutProgress
{
    InTransit = 1,
    Paid = 2,
    Failed = 3,
}

public sealed record PayoutState(PayoutProgress Progress, string? FailureReason);

// Pasarela que guarda la cuenta de cobro de cada club y le manda lo que ha ganado con los pases. La de verdad será Stripe
// Connect (una cuenta Express por club, con el alta y la cuenta bancaria en la propia Stripe); mientras tanto, una simulada
// que hace lo mismo sin mover dinero. Un fallo de conexión se lanza como excepción (se reintenta); un rechazo de la
// pasarela vuelve como resultado (el cobro falla y el importe vuelve al saldo).
public interface IClubPayoutProvider
{
    string Name { get; }

    bool Simulated { get; }

    // Abre (o retoma) el alta de la cuenta de cobro del club; `returnPath` es la página de la app a la que vuelve al acabar.
    Task<PayoutOnboardingLink> StartOnboardingAsync(Guid clubId, string? accountId, string returnPath, CancellationToken cancellationToken);

    Task<PayoutAccountState> GetAccountAsync(string accountId, CancellationToken cancellationToken);

    // Repetirlo con el mismo PayoutId devuelve el mismo envío: nunca paga dos veces.
    Task<PayoutSendResult> SendAsync(PayoutOrder order, CancellationToken cancellationToken);

    Task<PayoutState> GetPayoutAsync(string accountId, string reference, DateTimeOffset? expectedArrivalAt, CancellationToken cancellationToken);
}
