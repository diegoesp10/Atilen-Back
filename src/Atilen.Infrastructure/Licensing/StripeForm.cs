using System.Globalization;
using Atilen.Domain.Licensing;

namespace Atilen.Infrastructure.Licensing;

internal static class StripeForm
{
    // Marca de cada línea en los productos que crea la app (product metadata «item»).
    private const string ClubItem = "club";
    private const string StaffSeatItem = "staff_seat";
    private const string IndividualPlayerItem = "individual_player";
    private const string IndividualCoachItem = "individual_coach";
    private const string StoragePackItem = "storage_pack";
    private const string TeamItem = "team";

    // Con un periodo pagado, lo añadido se cobra ya (always_invoice); «last_change» queda en la metadata de la suscripción
    // y la factura la copia, para saber si es de técnicos, de equipos o de espacio.
    public static List<KeyValuePair<string, string>> MidPeriodForm(int chargeNowCents, string change) =>
    [
        new("proration_behavior", chargeNowCents > 0 ? "always_invoice" : "none"),
        new("metadata[last_change]", change),
    ];

    public static void AddLineItem(
        List<KeyValuePair<string, string>> form, int index, LicensePriceSettings price, BillingInterval interval, int quantity, string currency)
    {
        var unitAmountCents = price.PriceCents(interval);
        var key = $"line_items[{index}]";
        form.Add(new($"{key}[quantity]", quantity.ToString(CultureInfo.InvariantCulture)));
        if (price.StripePriceId(interval) is { Length: > 0 } priceId)
        {
            form.Add(new($"{key}[price]", priceId));
            return;
        }
        form.Add(new($"{key}[price_data][currency]", currency.ToLowerInvariant()));
        form.Add(new($"{key}[price_data][unit_amount]", unitAmountCents.ToString(CultureInfo.InvariantCulture)));
        form.Add(new($"{key}[price_data][recurring][interval]", Recurring(interval)));
        form.Add(new($"{key}[price_data][product_data][name]", ProductName(price.Item)));
        form.Add(new($"{key}[price_data][product_data][metadata][item]", ItemKey(price.Item)));
    }

    public static void AddItemPrice(List<KeyValuePair<string, string>> form, int index, LicensePriceSettings price, BillingInterval interval, string productId, string currency)
    {
        var key = $"items[{index}]";
        if (price.StripePriceId(interval) is { Length: > 0 } priceId)
        {
            form.Add(new($"{key}[price]", priceId));
            return;
        }
        form.Add(new($"{key}[price_data][product]", productId));
        form.Add(new($"{key}[price_data][currency]", currency.ToLowerInvariant()));
        form.Add(new($"{key}[price_data][unit_amount]", price.PriceCents(interval).ToString(CultureInfo.InvariantCulture)));
        form.Add(new($"{key}[price_data][recurring][interval]", Recurring(interval)));
    }

    private static string Recurring(BillingInterval interval) => interval == BillingInterval.Yearly ? "year" : "month";

    public static string ItemKey(LicenseItem item) => item switch
    {
        LicenseItem.StaffSeat => StaffSeatItem,
        LicenseItem.StoragePack => StoragePackItem,
        LicenseItem.Team => TeamItem,
        LicenseItem.IndividualPlayer => IndividualPlayerItem,
        LicenseItem.IndividualCoach => IndividualCoachItem,
        _ => ClubItem,
    };

    public static string HolderKey(LicenseHolder holder) => holder switch
    {
        LicenseHolder.Player => "player",
        LicenseHolder.Coach => "coach",
        _ => "club",
    };

    public static string ProductName(LicenseItem item) => item switch
    {
        LicenseItem.StaffSeat => "Atilen · Licencia de técnico",
        LicenseItem.StoragePack => "Atilen · Ampliación del espacio de vídeo",
        LicenseItem.Team => "Atilen · Equipo",
        LicenseItem.IndividualPlayer => "Atilen · Licencia individual de jugador",
        LicenseItem.IndividualCoach => "Atilen · Licencia individual de entrenador",
        _ => "Atilen · Licencia de club",
    };

    public static string Subscription(LicenseItem item, LicenseAddOns addOns) => item switch
    {
        LicenseItem.IndividualPlayer => "Licencia individual de jugador",
        LicenseItem.IndividualCoach => "Licencia individual de entrenador",
        _ => "Licencia de club"
            + (addOns.Teams > 0 ? addOns.Teams == 1 ? " + 1 equipo más" : $" + {addOns.Teams} equipos más" : "")
            + (addOns.StaffSeats > 0 ? addOns.StaffSeats == 1 ? " + 1 técnico" : $" + {addOns.StaffSeats} técnicos" : "")
            + (addOns.StoragePacks > 0 ? addOns.StoragePacks == 1 ? " + 1 ampliación de espacio" : $" + {addOns.StoragePacks} ampliaciones de espacio" : ""),
    };
}
