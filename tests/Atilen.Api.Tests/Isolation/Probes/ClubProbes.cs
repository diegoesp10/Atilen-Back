using static Atilen.Api.Tests.Isolation.Probe;

namespace Atilen.Api.Tests.Isolation.Probes;

// Lo que el club B gestiona de sus equipos: escudo, campo, ficha federativa, nombramientos, partidos propios, precios de
// los pases y el espacio de vídeo. Las rutas son de «mi club», pero llevan el equipo o lo creado: otro club no puede usarlas
// con lo de B.
internal static class ClubProbes
{
    private const string Mine = "/api/clubs/me";

    private static string Team(World w) => $"{Mine}/teams/{w.B.TeamId}";

    private static object OwnMatch(World w) => new
    {
        teamId = w.B.TeamId,
        kind = "Friendly",
        opponent = "Amistoso de B",
        title = (string?)null,
        kickoffAt = Dates.At(6, 11),
        venue = "Campo de B",
    };

    public static IEnumerable<Probe> All =>
    [
        Post("AddClubRosterEntry", Actor.ClubB, w => $"{Team(w)}/roster", _ => new { fullName = "Fichado de B", position = "Midfielder" })
            .Creates("rosterEntry", json => Item(json, "fullName", "Fichado de B")),
        Post("CreateAppointment", Actor.ClubB, _ => $"{Mine}/appointments", w => new
            {
                teamId = w.B.TeamId,
                coachName = "Segundo de B",
                email = (string?)null,
                role = "AssistantCoach",
                validUntil = (string?)null,
            })
            .Creates("appointment"),
        Post("CreateOwnMatch", Actor.ClubB, _ => $"{Mine}/attendance/own-matches", OwnMatch)
            .Creates("ownMatch", "matchId"),

        Get("GetClubRosterEntry", Actor.ClubB, w => $"{Team(w)}/roster/{w.B.RosterEntryId}"),
        Get("GetClubAgenda", Actor.ClubB, w => $"{Mine}/agenda?{Dates.Range}&teamId={w.B.TeamId}").Shows(w => w.B.UpcomingMatchId.ToString()),

        Put("UpdateClubRosterEntry", Actor.ClubB, w => $"{Team(w)}/roster/{w["rosterEntry"]}", _ => new { fullName = "Fichado de B", position = "Defender" }),
        Upload("UploadClubRosterPhoto", Actor.ClubB, HttpMethod.Put, w => $"{Team(w)}/roster/{w["rosterEntry"]}/photo", SampleFile.Png),
        Upload("UploadClubTeamCrest", Actor.ClubB, HttpMethod.Put, w => $"{Team(w)}/crest", SampleFile.Png),
        Put("SetClubTeamPitch", Actor.ClubB, w => $"{Team(w)}/pitch", _ => new { lengthM = 100, widthM = 64 }),
        Put("UpdateAppointment", Actor.ClubB, w => $"{Mine}/appointments/{w["appointment"]}", _ => new { validUntil = Dates.Day(200) }),
        Put("UpdateOwnMatch", Actor.ClubB, w => $"{Mine}/attendance/own-matches/{w["ownMatch"]}", OwnMatch),
        // Sin cuenta de cobro ni licencia contratada (el club está en la prueba gratuita): el dueño llega hasta esas reglas.
        Put("SetMatchPassPrice", Actor.ClubB, w => $"{Mine}/passes/prices/squads/{w.B.SquadId}/matches/{w.B.PlayedMatchId}", _ => new { sheetPriceCents = 300, videoPriceCents = 500 })
            .OwnerStopsAt("pass.price_needs_payout_account"),
        Put("ChangeTeamStoragePacks", Actor.ClubB, w => $"/api/licensing/club/teams/{w.B.TeamId}/storage-packs", _ => new { storagePacks = 0 })
            .OwnerStopsAt("license.storage_contract_required")
            .StrangersStopAt("club.team_not_in_club"),
        // Un club solo da de alta sus equipos y sus filiales: el de B no lo es de ningún otro. El dueño ya lo tiene, así que
        // se queda en eso, más lejos que los demás.
        Post("AddClubTeam", Actor.ClubB, _ => $"{Mine}/teams", w => new { teamId = w.B.TeamId })
            .OwnerStopsAt("club.team_already_in_club")
            .StrangersStopAt("club.team_not_filial"),
        Post("OpenClubSquad", Actor.ClubB, w => $"{Mine}/teams/{w.B.SecondTeamId}/squad", _ => new { matchId = (Guid?)null }),

        Delete("RemoveClubRosterEntry", Actor.ClubB, w => $"{Team(w)}/roster/{w["rosterEntry"]}"),
        Delete("RevokeAppointment", Actor.ClubB, w => $"{Mine}/appointments/{w["appointment"]}"),
        Delete("DeleteOwnMatch", Actor.ClubB, w => $"{Mine}/attendance/own-matches/{w["ownMatch"]}"),
        Delete("RemoveClubTeam", Actor.ClubB, w => $"{Mine}/teams/{w.B.SecondTeamId}")
            .StrangersStopAt("club.team_not_in_club"),
    ];
}
