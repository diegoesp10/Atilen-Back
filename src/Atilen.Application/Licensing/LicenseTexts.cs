using Atilen.Domain.Licensing;

namespace Atilen.Application.Licensing;

internal static class LicenseTexts
{
    public static string Staff(int count) => count == 1 ? "1 técnico" : $"{count} técnicos";

    public static string StoragePacks(int count) => count == 1 ? "1 ampliación de espacio" : $"{count} ampliaciones de espacio";

    // Los equipos que se pagan aparte de la licencia de club, que lleva el primero.
    public static string ExtraTeams(int count) => count == 1 ? "1 equipo más" : $"{count} equipos más";

    public static string Interval(BillingInterval interval) => interval == BillingInterval.Yearly ? "anual" : "mensual";

    // «club + 2 técnicos, mensual»: lo que se paga y cada cuánto.
    public static string Plan(AccountLicense license, LicenseAddOns addOns, BillingInterval interval) =>
        $"{Subscription(license, addOns)}, {Interval(interval)}";

    public static string Money(int cents, string currency) =>
        $"{cents / 100m:0.00} {(currency == "EUR" ? "€" : currency)}".Replace('.', ',');

    // Lo que se cobra al momento al añadir algo a mitad de periodo («, 1,25 € cobrados ahora»); nada si no se cobra.
    public static string ChargedNow(int cents, string currency) => cents > 0 ? $", {Money(cents, currency)} cobrados ahora" : "";

    public static string Subscription(AccountLicense license, LicenseAddOns addOns) => license.Holder switch
    {
        LicenseHolder.Player => "individual de jugador",
        LicenseHolder.Coach => "individual de entrenador",
        _ => "club" + (addOns.Teams > 0 ? $" + {ExtraTeams(addOns.Teams)}" : "") + (addOns.StaffSeats > 0 ? $" + {Staff(addOns.StaffSeats)}" : "")
            + (addOns.StoragePacks > 0 ? $" + {StoragePacks(addOns.StoragePacks)}" : ""),
    };
}
