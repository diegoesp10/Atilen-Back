using System.Buffers.Text;
using System.Security.Cryptography;
using static Atilen.Api.Tests.Isolation.Probe;

namespace Atilen.Api.Tests.Isolation.Probes;

// Lo de cada cuenta que lleva su identificador en la ruta (avisos, seguimientos, dispositivos de avisos) y las fotos y
// fichas que solo ven los de dentro de la plantilla de B.
internal static class AccountProbes
{
    private static readonly IReadOnlyList<Actor> AllButPlayerB = [Actor.Anonymous, Actor.ClubA, Actor.CoachA, Actor.PlayerA, Actor.ClubB, Actor.CoachB];

    private static readonly IReadOnlyList<Actor> AllButCoachB = [Actor.Anonymous, Actor.ClubA, Actor.CoachA, Actor.PlayerA, Actor.ClubB, Actor.PlayerB];

    public static IEnumerable<Probe> All =>
    [
        // La convocatoria publicada le deja un aviso al jugador de B.
        Get("GetMyAlerts", Actor.PlayerB, _ => "/api/alerts")
            .Creates("alert", json => json.GetProperty("alerts")[0]) with { Strangers = [] },
        Post("Follow", Actor.CoachB, _ => "/api/follows", w => new { kind = "Team", teamId = w.A.RivalTeamId, rosterEntryId = (Guid?)null, note = "Seguir" })
            .Creates("follow") with { Strangers = [] },
        Post("SubscribePush", Actor.PlayerB, _ => "/api/push/devices", _ => new { endpoint = "https://fcm.googleapis.com/fcm/send/jugador-b", p256dh = PushKey, auth = PushAuth, label = "Móvil de B" })
            .Creates("pushDevice", json => json.GetProperty("devices")[0]) with { Strangers = [] },
        Upload("UploadMyPhoto", Actor.PlayerB, HttpMethod.Put, _ => "/api/players/me/photo", SampleFile.Png)
            .Prepares() with { Strangers = [] },
        Upload("UploadClubRosterPhoto", Actor.ClubB, HttpMethod.Put, w => $"/api/clubs/me/teams/{w.B.TeamId}/roster/{w.B.RosterEntryId}/photo", SampleFile.Png)
            .Prepares() with { Strangers = [] },

        Get("GetPlayerPhoto", Actor.CoachB, w => $"/api/players/{w.B.PlayerId}/photo"),
        Get("GetRosterPhoto", Actor.CoachB, w => $"/api/teams/{w.B.TeamId}/roster/{w.B.RosterEntryId}/photo"),
        Get("GetPlayerCard", Actor.CoachB, w => $"/api/teams/{w.B.TeamId}/roster/{w.B.RosterEntryId}").Shows(_ => "\"extended\":true"),

        Post("MarkAlertsSeen", Actor.PlayerB, _ => "/api/alerts/seen", w => new { alertIds = new[] { w["alert"] } })
            .IgnoringOthers() with { Strangers = AllButPlayerB },
        Get("Search", Actor.CoachB, _ => "/api/search?q=Portero").Shows(w => w.B.SquadId.ToString()),
        Post("MarkAlertRead", Actor.PlayerB, w => $"/api/alerts/{w["alert"]}/read") with { Strangers = AllButPlayerB },
        Put("UpdateFollowNote", Actor.CoachB, w => $"/api/follows/{w["follow"]}/note", _ => new { note = "Nota de B" }) with { Strangers = AllButCoachB },
        Delete("Unfollow", Actor.CoachB, w => $"/api/follows/{w["follow"]}") with { Strangers = AllButCoachB },
        Delete("RemovePushDevice", Actor.PlayerB, w => $"/api/push/devices/{w["pushDevice"]}") with { Strangers = AllButPlayerB },
    ];

    // Lo que manda el navegador al suscribirse: su clave pública P-256 (65 bytes, sin comprimir) y 16 bytes de secreto, en
    // base64url.
    private static readonly string PushKey = NewPushKey();

    private static readonly string PushAuth = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(16));

    private static string NewPushKey()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var point = key.ExportParameters(includePrivateParameters: false).Q;
        return Base64Url.EncodeToString([0x04, .. point.X!, .. point.Y!]);
    }
}
