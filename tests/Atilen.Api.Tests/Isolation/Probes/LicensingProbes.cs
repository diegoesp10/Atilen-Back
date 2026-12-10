using static Atilen.Api.Tests.Isolation.Probe;

namespace Atilen.Api.Tests.Isolation.Probes;

// Los pagos de licencia que empieza una cuenta: la sesión de pago es suya y nadie más puede verla, simularla ni confirmarla.
internal static class LicensingProbes
{
    private static readonly IReadOnlyList<Actor> AllButClubB = [Actor.Anonymous, Actor.ClubA, Actor.CoachA, Actor.PlayerA, Actor.CoachB, Actor.PlayerB, Actor.FreeCoach];

    private static readonly IReadOnlyList<Actor> AllButFreeCoach = [Actor.Anonymous, Actor.ClubA, Actor.CoachA, Actor.PlayerA, Actor.ClubB, Actor.CoachB, Actor.PlayerB];

    public static IEnumerable<Probe> All =>
    [
        Post("BeginLicenseCheckout", Actor.ClubB, _ => "/api/licensing/club/checkout", _ => new { interval = "Monthly", staffSeats = 1 })
            .Creates("clubCheckout", "sessionId") with { Strangers = [] },
        Post("BeginMyLicenseCheckout", Actor.FreeCoach, _ => "/api/licensing/me/checkout", _ => new { interval = "Monthly" })
            .Creates("coachCheckout", "sessionId") with { Strangers = [] },
        Post("SimulateLicensePayment", Actor.FreeCoach, w => $"/api/licensing/checkout/{w["coachCheckout"]}/simulate", _ => new { outcome = "Succeeded" })
            .Prepares() with { Strangers = [] },

        Get("GetLicenseCheckout", Actor.ClubB, w => $"/api/licensing/checkout/{w["clubCheckout"]}") with { Strangers = AllButClubB },
        Post("SimulateLicensePayment", Actor.ClubB, w => $"/api/licensing/checkout/{w["clubCheckout"]}/simulate", _ => new { outcome = "Succeeded" }) with { Strangers = AllButClubB },
        Post("ConfirmLicensePayment", Actor.ClubB, w => $"/api/licensing/checkout/{w["clubCheckout"]}/confirm") with { Strangers = AllButClubB },
        Post("ConfirmMyLicensePayment", Actor.FreeCoach, w => $"/api/licensing/me/checkout/{w["coachCheckout"]}/confirm") with { Strangers = AllButFreeCoach },
    ];
}
