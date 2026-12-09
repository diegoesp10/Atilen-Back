namespace Atilen.Domain.Licensing;

public enum LicensePaymentKind
{
    // Alta de la suscripción (pago en la pasarela).
    Subscription = 1,
    // Cobro automático de un periodo nuevo.
    Renewal = 2,
    // Técnicos añadidos a mitad de periodo: su parte proporcional hasta la renovación.
    StaffSeats = 3,
    // Espacio de vídeo ampliado a mitad de periodo: igual.
    StoragePacks = 4,
    // Equipos añadidos a mitad de periodo: igual.
    Teams = 5,
}
