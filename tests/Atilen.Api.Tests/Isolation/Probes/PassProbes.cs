using static Atilen.Api.Tests.Isolation.Probe;

namespace Atilen.Api.Tests.Isolation.Probes;

// Las solicitudes de pase, que sí cruzan clubes: solo se piden a plantillas públicas, así que aquí la plantilla pública es
// la del club A y las cuentas de B le piden pases. Cada solicitud la responde el club A y la retira quien la hizo; nadie
// más puede tocarla.
internal static class PassProbes
{
    private static readonly IReadOnlyList<Actor> AllButClubA = [Actor.Anonymous, Actor.CoachA, Actor.PlayerA, Actor.ClubB, Actor.CoachB, Actor.PlayerB];

    private static readonly IReadOnlyList<Actor> AllButClubB = [Actor.Anonymous, Actor.ClubA, Actor.CoachA, Actor.PlayerA, Actor.CoachB, Actor.PlayerB];

    private static object Ask(World w) => new { squadId = w.A.SquadId, matchId = w.A.PlayedMatchId, wantsSheet = true, wantsVideo = false, message = "Para verlo" };

    public static IEnumerable<Probe> All =>
    [
        Put("SetSquadVisibility", Actor.CoachA, w => $"/api/squads/{w.A.SquadId}/visibility", _ => new { visibility = "Public" })
            .Prepares() with { Strangers = [] },
        Put("RecordMatchSheet", Actor.CoachA, w => $"/api/squads/{w.A.SquadId}/matches/{w.A.PlayedMatchId}/sheet", w => new
            {
                entries = new[] { new { squadPlayerId = w.A.LinkedSquadPlayerId, played = true, started = true, minutesPlayed = 90, goals = 0, assists = 0, shots = 0, shotsOnTarget = 0, keyPasses = 0, tackles = 0, interceptions = 0, saves = 0, yellowCards = 0, redCard = false } },
            })
            .Prepares() with { Strangers = [] },
        Post("CreatePassRequest", Actor.PlayerB, _ => "/api/passes/requests", Ask)
            .Creates("passToApprove") with { Strangers = [] },
        Post("CreatePassRequest", Actor.CoachB, _ => "/api/passes/requests", Ask)
            .Creates("passToReject") with { Strangers = [] },
        Post("CreatePassRequest", Actor.ClubB, _ => "/api/passes/requests", Ask)
            .Creates("passToCancel") with { Strangers = [] },
        Get("GetMyAlertsClub", Actor.ClubA, _ => "/api/clubs/me/alerts")
            .Creates("clubAlert", json => json.GetProperty("alerts")[0]) with { Strangers = [] },

        Post("MarkAlertsSeenClub", Actor.ClubA, _ => "/api/clubs/me/alerts/seen", w => new { alertIds = new[] { w["clubAlert"] } })
            .IgnoringOthers() with { Strangers = AllButClubA },
        // A la plantilla privada de B no se le piden pases: los demás se quedan ahí; su propio club, en que es suya.
        Post("CreatePassRequest", Actor.ClubB, _ => "/api/passes/requests", w => new { squadId = w.B.SquadId, matchId = w.B.PlayedMatchId, wantsSheet = true, wantsVideo = false, message = (string?)null })
            .OwnerStopsAt("pass.own_team"),
        Post("MarkAlertReadClub", Actor.ClubA, w => $"/api/clubs/me/alerts/{w["clubAlert"]}/read") with { Strangers = AllButClubA },
        Post("ApprovePassRequest", Actor.ClubA, w => $"/api/clubs/me/passes/requests/{w["passToApprove"]}/approve", _ => new { includesSheet = true, includesVideo = false, allowsDownload = false, priceCents = (int?)null })
            with { Strangers = AllButClubA },
        Post("RejectPassRequest", Actor.ClubA, w => $"/api/clubs/me/passes/requests/{w["passToReject"]}/reject") with { Strangers = AllButClubA },
        Delete("CancelPassRequest", Actor.ClubB, w => $"/api/passes/requests/{w["passToCancel"]}") with { Strangers = AllButClubB },
    ];
}
