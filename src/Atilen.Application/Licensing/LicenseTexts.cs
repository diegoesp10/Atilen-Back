using Atilen.Domain.Licensing;

namespace Atilen.Application.Licensing;

internal static class LicenseTexts
{
    public static string Staff(int count) => count == 1 ? "1 técnico" : $"{count} técnicos";

    public static string StoragePacks(int count) => count == 1 ? "1 ampliación de espacio" : $"{count} ampliaciones de espacio";

    // Los equipos que se pagan aparte de la licencia de club, que lleva el primero.
    public static string ExtraTeams(int count) => count == 1 ? "1 equipo más" : $"{count} equipos más";

    public static string Subscription(AccountLicense license, LicenseAddOns addOns) => license.Holder switch
    {
        LicenseHolder.Player => "individual de jugador",
        LicenseHolder.Coach => "individual de entrenador",
        _ => "club" + (addOns.Teams > 0 ? $" + {ExtraTeams(addOns.Teams)}" : "") + (addOns.StaffSeats > 0 ? $" + {Staff(addOns.StaffSeats)}" : "")
            + (addOns.StoragePacks > 0 ? $" + {StoragePacks(addOns.StoragePacks)}" : ""),
    };
}
