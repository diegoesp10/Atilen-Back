namespace Atilen.Domain.Licensing;

// Lo que una suscripción de club paga aparte de la licencia, por cantidad: las licencias de técnico, los equipos y las
// ampliaciones del espacio de vídeo. La individual no lleva nada.
public sealed record LicenseAddOns(int StaffSeats, int Teams, int StoragePacks)
{
    public static readonly LicenseAddOns None = new(0, 0, 0);

    // Los conceptos por cantidad, en el orden en que salen en la factura.
    public static readonly IReadOnlyList<LicenseItem> Items = [LicenseItem.StaffSeat, LicenseItem.Team, LicenseItem.StoragePack];

    public int Quantity(LicenseItem item) => item switch
    {
        LicenseItem.StaffSeat => StaffSeats,
        LicenseItem.Team => Teams,
        LicenseItem.StoragePack => StoragePacks,
        _ => 0,
    };
}
