using System.ComponentModel;
using Atilen.Domain.Passes;

namespace Atilen.Application.Passes;

public sealed record PayoutAccountDto(
    PayoutAccountStatus Status,
    [property: Description("Últimos cuatro dígitos de la cuenta bancaria, para reconocerla; el número entero solo lo tiene la pasarela.")]
    string? BankLast4,
    DateTimeOffset? ActivatedAt);

public sealed record ClubPayoutDto(
    Guid Id,
    int AmountCents,
    string Currency,
    [property: Description("Requested (pedido a la pasarela), InTransit (de camino al banco), Paid (llegó) o Failed (volvió al saldo).")]
    ClubPayoutStatus Status,
    [property: Description("Lo mandó la app sola porque el saldo llevaba demasiado tiempo sin cobrarse.")]
    bool Automatic,
    string? BankLast4,
    string RequestedBy,
    DateTimeOffset RequestedAt,
    DateTimeOffset? ExpectedArrivalAt,
    DateTimeOffset? PaidAt,
    DateTimeOffset? FailedAt,
    string? FailureReason);

public sealed record PassMovementDto(
    Guid Id,
    DateTimeOffset OccurredAt,
    [property: Description("Sale (venta de un pase), Payout (cobro a la cuenta del club) o PayoutReturned (cobro que volvió al saldo).")]
    PassTransactionKind Kind,
    string Description,
    [property: Description("El comprador en una venta; quien pidió el cobro (null si lo mandó la app sola).")]
    string? Actor,
    int GrossCents,
    [property: Description("Lo que suma o resta al saldo del club.")]
    int ClubCents,
    int PlatformCents,
    [property: Description("Saldo del club tras este movimiento.")]
    int BalanceAfterCents,
    string Currency,
    ClubPayoutStatus? PayoutStatus);

public sealed record ClubPayoutsDto(
    [property: Description("Lo acumulado que el club puede cobrar ya.")]
    int BalanceCents,
    [property: Description("Cobros pedidos que van de camino al banco.")]
    int InTransitCents,
    [property: Description("Lo que ya ha llegado al banco del club.")]
    int PaidOutCents,
    [property: Description("Lo ganado con pases desde el principio: la parte del club de cada venta.")]
    int EarnedCents,
    [property: Description("Mínimo para pedir un cobro (Passes:MinPayoutCents).")]
    int MinPayoutCents,
    [property: Description("Días que puede pasar el saldo sin cobrarse antes de que la app lo mande sola (Passes:AutoPayoutDays).")]
    int AutoPayoutDays,
    string Currency,
    int ClubSharePercent,
    [property: Description("Con saldo sin cobrar, el día en que la app lo manda sola a la cuenta del club (Passes:AutoPayoutDays).")]
    DateTimeOffset? AutoPayoutOn,
    [property: Description("null: el club aún no ha dado de alta su cuenta de cobro.")]
    PayoutAccountDto? Account,
    [property: Description("La pasarela de cobros es la simulada: no mueve dinero de verdad.")]
    bool Simulated,
    IReadOnlyList<ClubPayoutDto> Payouts,
    [property: Description("Los movimientos del saldo, del más reciente al más antiguo (hasta 200).")]
    IReadOnlyList<PassMovementDto> Movements);

public sealed record PayoutOnboardingDto(
    [property: Description("Adónde ir: el alta en la pasarela (dirección de fuera) o, si no hace falta, la página de cobros de la app.")]
    string Url);
