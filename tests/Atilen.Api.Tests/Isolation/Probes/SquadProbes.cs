using static Atilen.Api.Tests.Isolation.Probe;

namespace Atilen.Api.Tests.Isolation.Probes;

// La plantilla del club B: su detalle, sus fichas y sus ajustes.
internal static class SquadProbes
{
    private static string Squad(World w) => $"/api/squads/{w.B.SquadId}";

    public static IEnumerable<Probe> All =>
    [
        Post("AddSquadPlayer", Actor.CoachB, w => $"{Squad(w)}/players", _ => new { fullName = "Nuevo de B", position = "Midfielder", shirtNumber = 8 })
            .Creates("squadPlayer"),
        Get("GetSquad", Actor.CoachB, w => Squad(w)),
        Get("GetSquadStamp", Actor.CoachB, w => $"{Squad(w)}/stamp"),
        Put("UpdateSquadPlayer", Actor.CoachB, w => $"{Squad(w)}/players/{w["squadPlayer"]}", _ => new { fullName = "Nuevo de B", position = "Defender", shirtNumber = 4 }),
        Post("GeneratePlayerInviteCode", Actor.CoachB, w => $"{Squad(w)}/players/{w.B.SquadPlayerId}/invite-code"),
        Put("SetSquadVisibility", Actor.CoachB, w => $"{Squad(w)}/visibility", _ => new { visibility = "Private" }),
        Put("SetSquadCallUpSize", Actor.CoachB, w => $"{Squad(w)}/call-up-size", _ => new { size = 18 }),
        Delete("RemoveSquadPlayer", Actor.CoachB, w => $"{Squad(w)}/players/{w["squadPlayer"]}"),
        Post("ReinstateSquadPlayer", Actor.CoachB, w => $"{Squad(w)}/players/{w["squadPlayer"]}/reinstate"),
    ];
}
