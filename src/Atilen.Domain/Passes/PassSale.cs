using Atilen.Domain.Common;

namespace Atilen.Domain.Passes;

// Cobro de un pase con su reparto: el porcentaje del club se guarda en cada venta, así cambiarlo no reescribe el pasado.
public sealed class PassSale : AggregateRoot
{
    public Guid PassId { get; private set; }
    public Guid ClubId { get; private set; }
    public Guid MatchId { get; private set; }
    public Guid BuyerUserId { get; private set; }
    public int AmountCents { get; private set; }
    public int ClubSharePercent { get; private set; }
    public int ClubShareCents { get; private set; }
    public int PlatformShareCents { get; private set; }
    public string Currency { get; private set; } = "EUR";
    public string Provider { get; private set; } = string.Empty;
    public string PaymentReference { get; private set; } = string.Empty;
    public DateTimeOffset PaidAt { get; private set; }

    private PassSale() { }

    public static PassSale Record(
        MatchPass pass, Guid buyerUserId, int clubSharePercent, string provider, string paymentReference, DateTimeOffset now)
    {
        var percent = Guard.InRange(clubSharePercent, 0, 100, "porcentaje del club");
        var clubShare = (int)Math.Round(pass.PriceCents * percent / 100m, MidpointRounding.AwayFromZero);

        return new PassSale
        {
            Id = NewId(),
            PassId = pass.Id,
            ClubId = pass.ClubId,
            MatchId = pass.MatchId,
            BuyerUserId = Guard.NotEmpty(buyerUserId, nameof(buyerUserId)),
            AmountCents = pass.PriceCents,
            ClubSharePercent = percent,
            ClubShareCents = clubShare,
            PlatformShareCents = pass.PriceCents - clubShare,
            Currency = pass.Currency,
            Provider = Guard.NotEmpty(provider, "proveedor", 30),
            PaymentReference = Guard.NotEmpty(paymentReference, "referencia de pago", 200),
            PaidAt = now,
        };
    }
}
