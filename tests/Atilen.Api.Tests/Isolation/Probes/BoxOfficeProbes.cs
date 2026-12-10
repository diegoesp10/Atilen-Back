using static Atilen.Api.Tests.Isolation.Probe;

namespace Atilen.Api.Tests.Isolation.Probes;

// La taquilla del club B: la asistencia de su partido jugado en casa y la venta en directo (que solo se abre el día del
// partido: un amistoso de hoy) con su enlace para la puerta.
internal static class BoxOfficeProbes
{
    private static readonly Guid Device = Guid.Parse("6d1f5c2a-0b7e-4f3a-9d8c-1a2b3c4d5e6f");

    private static string Match(World w) => $"/api/clubs/me/attendance/matches/{w.B.PlayedMatchId}";

    private static string Live(World w) => $"/api/clubs/me/attendance/matches/{w["todayMatch"]}/box-office";

    public static IEnumerable<Probe> All =>
    [
        Post("CreateOwnMatch", Actor.ClubB, _ => "/api/clubs/me/attendance/own-matches", w => new
            {
                teamId = w.B.TeamId,
                kind = "Friendly",
                opponent = "Amistoso de hoy",
                title = (string?)null,
                kickoffAt = DateTimeOffset.UtcNow,
                venue = "Campo de B",
            })
            .Creates("todayMatch", "matchId") with { Strangers = [] },
        Put("RecordMatchAttendance", Actor.ClubB, Match, _ => new { freeEntries = 25, tickets = (object?)null, notes = "Taquilla de B", stamp = (string?)null })
            .Prepares(),
        Put("SetBoxOfficeTickets", Actor.ClubB, w => $"{Live(w)}/tickets", _ => new { tickets = new[] { new { id = (Guid?)null, name = "General de B", priceCents = 500 } } })
            .Prepares(),

        Get("GetClubAttendance", Actor.ClubB, w => $"/api/clubs/me/attendance?teamId={w.B.TeamId}").Shows(w => w.B.PlayedMatchId.ToString()),
        Get("ExportClubAttendance", Actor.ClubB, w => $"/api/clubs/me/attendance/export?teamId={w.B.TeamId}&format=csv").Shows(_ => "Rival sin club de B"),
        Get("GetBoxOffice", Actor.ClubB, Live),
        Get("GetBoxOfficeStamp", Actor.ClubB, w => $"{Live(w)}/stamp"),

        Post("OpenBoxOffice", Actor.ClubB, w => $"{Live(w)}/open", _ => new { tickets = (object?)null, deviceId = Device }),
        Post("RecordBoxOfficeEntries", Actor.ClubB, w => $"{Live(w)}/entries", _ => new
        {
            deviceId = Device,
            operations = new[] { new { id = Guid.NewGuid(), kind = "Enter", ticketId = (Guid?)null, at = DateTimeOffset.UtcNow } },
        }),
        Post("CreateBoxOfficeDoorLink", Actor.ClubB, w => $"{Live(w)}/door-link"),
        Delete("RemoveBoxOfficeDoorLink", Actor.ClubB, w => $"{Live(w)}/door-link"),
        Post("CloseBoxOffice", Actor.ClubB, w => $"{Live(w)}/close?deviceId={Device}"),
        Delete("DeleteMatchAttendance", Actor.ClubB, Match),
    ];
}
