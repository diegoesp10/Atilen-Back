using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;

namespace Atilen.Domain.Licensing;

// Pago de una licencia a través de la pasarela: el alta de una suscripción (sesión de Checkout), cada renovación
// (factura) o lo que se añade a mitad de periodo (técnicos, equipos o espacio). Es el rastro que enlaza con Stripe y su
// webhook; de quién es lo dice su licencia.
public sealed class LicensePayment : AggregateRoot
{
    public Guid LicenseId { get; private set; }
    public LicensePaymentKind Kind { get; private set; }
    public BillingInterval Interval { get; private set; }
    // Licencias de técnico, equipos y ampliaciones de espacio de la suscripción con este pago (0 en la individual).
    public int StaffSeats { get; private set; }
    public int Teams { get; private set; }
    public int StoragePacks { get; private set; }
    public int Months { get; private set; }
    // Lo que se cobra en este pago (0 si se contrata durante la prueba: el primer cobro llega al acabarla).
    public int AmountCents { get; private set; }
    // Precio de cada periodo de la suscripción (licencia de club más técnicos, equipos y espacio, o la individual).
    public int PeriodPriceCents { get; private set; }
    public string Currency { get; private set; } = "EUR";
    public string Provider { get; private set; } = string.Empty;
    public string SessionId { get; private set; } = string.Empty;
    public PaymentStatus Status { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? PaidAt { get; private set; }

    private LicensePayment() { }

    public LicenseAddOns AddOns => new(StaffSeats, Teams, StoragePacks);

    public static LicensePayment Begin(
        AccountLicense license, LicensePaymentKind kind, BillingInterval interval, LicenseAddOns addOns, int amountCents, int periodPriceCents,
        string currency, string provider, string sessionId, DateTimeOffset now)
    {
        if (!Enum.IsDefined(interval)) throw new DomainException(ErrorCode.LicensePlanInvalid);
        license.EnsureAddOnsFit(addOns);
        Guard.NotNegative(amountCents, "importe");
        Guard.NotNegative(periodPriceCents, "precio");
        return new LicensePayment
        {
            Id = NewId(),
            LicenseId = license.Id,
            Kind = kind,
            Interval = interval,
            StaffSeats = Guard.NotNegative(addOns.StaffSeats, "técnicos"),
            Teams = Guard.NotNegative(addOns.Teams, "equipos"),
            StoragePacks = Guard.NotNegative(addOns.StoragePacks, "ampliaciones de espacio"),
            Months = interval.Months(),
            AmountCents = amountCents,
            PeriodPriceCents = periodPriceCents,
            Currency = Guard.NotEmpty(currency, "moneda", 3),
            Provider = Guard.NotEmpty(provider, "pasarela", 40),
            SessionId = Guard.NotEmpty(sessionId, "sesión", 120),
            Status = PaymentStatus.Pending,
            CreatedAt = now,
        };
    }

    // Motivo del rechazo de un cobro fallido, tal como lo da la pasarela.
    public string? FailureReason { get; private set; }

    public bool IsPaid => Status == PaymentStatus.Paid;

    public void MarkFailed(string reason)
    {
        if (Status == PaymentStatus.Paid)
            throw new DomainException(ErrorCode.LicensePaymentAlreadyPaid);
        Status = PaymentStatus.Failed;
        FailureReason = Guard.NotEmpty(reason, "motivo", 300);
    }

    public void MarkPaid(DateTimeOffset now)
    {
        if (Status == PaymentStatus.Paid)
            throw new DomainException(ErrorCode.LicensePaymentAlreadyPaid);
        if (Status == PaymentStatus.Cancelled)
            throw new DomainException(ErrorCode.LicensePaymentCancelled);
        Status = PaymentStatus.Paid;
        PaidAt = now;
    }

    public void Cancel()
    {
        if (Status == PaymentStatus.Paid)
            throw new DomainException(ErrorCode.LicensePaymentAlreadyPaid);
        Status = PaymentStatus.Cancelled;
    }
}
