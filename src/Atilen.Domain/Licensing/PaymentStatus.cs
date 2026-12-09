namespace Atilen.Domain.Licensing;

public enum PaymentStatus
{
    Pending = 1,
    Paid = 2,
    Cancelled = 3,
    // Cobro rechazado (tarjeta denegada, sin fondos...): la pasarela lo reintenta y, si se agotan los intentos, da la
    // suscripción por terminada.
    Failed = 4,
}
