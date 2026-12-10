namespace Atilen.Application.Passes;

// Los precios de los pases en el registro de actividad: «gratis», «2,00 €» o, en un partido, «el del club».
internal static class PassPriceText
{
    public static string Of(int cents, string currency) => cents == 0 ? "gratis" : Licensing.LicenseTexts.Money(cents, currency);

    public static string OrClub(int? cents, string currency) => cents is { } value ? Of(value, currency) : "el del club";
}
