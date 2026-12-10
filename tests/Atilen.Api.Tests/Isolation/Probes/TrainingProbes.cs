using static Atilen.Api.Tests.Isolation.Probe;

namespace Atilen.Api.Tests.Isolation.Probes;

// Ejercicios, entrenamientos, jugadores de prueba y convocatorias de la plantilla del club B, y lo que su jugador hace con
// ellos.
internal static class TrainingProbes
{
    private static string Squad(World w) => $"/api/squads/{w.B.SquadId}";

    private static object Exercise(string name) => new { name, type = "Tactical", durationMinutes = 15, description = (string?)null, material = (string?)null };

    private static object Training(string title) => new
    {
        kind = "Season",
        title,
        startsAt = Dates.At(2, 18),
        durationMinutes = 90,
        location = "Campo de B",
        notes = (string?)null,
        items = (object?)null,
        repeatWeekdays = (object?)null,
        repeatUntil = (object?)null,
    };

    public static IEnumerable<Probe> All =>
    [
        Post("CreateExercise", Actor.CoachB, w => $"{Squad(w)}/exercises", _ => Exercise("Rondo de B"))
            .Creates("exercise", json => Item(json, "name", "Rondo de B")),
        Post("PlanTraining", Actor.CoachB, w => $"{Squad(w)}/trainings", _ => Training("Entreno de B"))
            .Creates("training", json => Item(json, "title", "Entreno de B")),
        Post("CreateTrialPlayer", Actor.CoachB, w => $"{Squad(w)}/trial-players", _ => new { fullName = "Probado de B", notes = (string?)null })
            .Creates("trialPlayer"),
        Post("CreateTrialPlayer", Actor.CoachB, w => $"{Squad(w)}/trial-players", _ => new { fullName = "Fichado de B", notes = (string?)null })
            .Creates("signedTrialPlayer") with { Strangers = [] },
        Post("AddTrialPlayerToTraining", Actor.CoachB, w => $"{Squad(w)}/trainings/{w["training"]}/trial-players",
                w => new { trialPlayerId = w["trialPlayer"], fullName = (string?)null, notes = (string?)null })
            .Prepares(),
        Put("SaveMatchCallUp", Actor.CoachB, w => $"{Squad(w)}/matches/{w.B.UpcomingMatchId}/callup", w => new
            {
                calledSquadPlayerIds = new[] { w.B.LinkedSquadPlayerId, w.B.SquadPlayerId },
                meetAt = (DateTimeOffset?)null,
                meetGroundId = (Guid?)null,
                meetPlace = "Campo de B",
                notes = (string?)null,
                publish = true,
                size = 16,
            })
            .Creates("callUp"),

        Get("ListExercises", Actor.CoachB, w => $"{Squad(w)}/exercises"),
        Get("ListTrainings", Actor.CoachB, w => $"{Squad(w)}/trainings?{Dates.Range}"),
        Get("GetTraining", Actor.CoachB, w => $"{Squad(w)}/trainings/{w["training"]}"),
        Get("GetSquadTrainingAttendance", Actor.CoachB, w => $"{Squad(w)}/trainings/attendance?{Dates.Range}"),
        Get("ListTrialPlayers", Actor.CoachB, w => $"{Squad(w)}/trial-players"),
        Get("GetSquadAgenda", Actor.CoachB, w => $"{Squad(w)}/agenda?{Dates.Range}"),
        Get("GetSquadGrounds", Actor.CoachB, w => $"{Squad(w)}/grounds"),
        Get("ListSquadCallUps", Actor.CoachB, w => $"{Squad(w)}/callups"),
        Get("GetMatchCallUp", Actor.CoachB, w => $"{Squad(w)}/matches/{w.B.UpcomingMatchId}/callup"),
        Get("GetMyTrainingAttendance", Actor.PlayerB, w => $"/api/players/me/trainings/attendance?squadId={w.B.SquadId}&{Dates.Range}")
            .Shows(w => w.B.SquadId.ToString()),
        Get("GetMatchCallUpStamp", Actor.CoachB, w => $"{Squad(w)}/matches/{w.B.UpcomingMatchId}/callup/stamp"),

        Put("UpdateExercise", Actor.CoachB, w => $"{Squad(w)}/exercises/{w["exercise"]}", _ => Exercise("Rondo de B")),
        Put("UpdateTraining", Actor.CoachB, w => $"{Squad(w)}/trainings/{w["training"]}", _ => Training("Entreno de B")),
        Put("SetTrainingItems", Actor.CoachB, w => $"{Squad(w)}/trainings/{w["training"]}/items", w => new
        {
            items = new[] { new { exerciseId = w["exercise"], name = "Rondo de B", type = "Tactical", durationMinutes = 15, notes = (string?)null } },
        }),
        Put("SetTrainingAttendance", Actor.CoachB, w => $"{Squad(w)}/trainings/{w["training"]}/attendance", w => new
        {
            entries = new[] { new { squadPlayerId = (Guid?)w.B.LinkedSquadPlayerId, trialPlayerId = (Guid?)null, status = "WillMiss", reason = "Viaje" } },
        }),
        Post("ResendMatchCallUp", Actor.CoachB, w => $"{Squad(w)}/matches/{w.B.UpcomingMatchId}/callup/resend"),
        Put("ReportTrainingAbsence", Actor.PlayerB, w => $"/api/players/me/trainings/{w["training"]}/absence", _ => new { willMiss = true, reason = "Examen" }),
        Put("MarkCallUpSeen", Actor.PlayerB, w => $"/api/players/me/callups/{w["callUp"]}/seen", _ => new { }),
        Put("RespondCallUp", Actor.PlayerB, w => $"/api/players/me/callups/{w["callUp"]}/response", _ => new { response = "Confirmed" }),
        Put("UpdateTrialPlayer", Actor.CoachB, w => $"{Squad(w)}/trial-players/{w["trialPlayer"]}", _ => new { fullName = "Probado de B", notes = "Rápido" }),

        Delete("RemoveTrialPlayerFromTraining", Actor.CoachB, w => $"{Squad(w)}/trainings/{w["training"]}/trial-players/{w["trialPlayer"]}"),
        Post("PromoteTrialPlayer", Actor.CoachB, w => $"{Squad(w)}/trial-players/{w["signedTrialPlayer"]}/promote", _ => new { position = "Forward", shirtNumber = 11 }),
        Delete("DeleteTrialPlayer", Actor.CoachB, w => $"{Squad(w)}/trial-players/{w["trialPlayer"]}"),
        Delete("DeleteExercise", Actor.CoachB, w => $"{Squad(w)}/exercises/{w["exercise"]}"),
        Delete("DeleteTraining", Actor.CoachB, w => $"{Squad(w)}/trainings/{w["training"]}"),
    ];
}
