using static Atilen.Api.Tests.Isolation.Probe;

namespace Atilen.Api.Tests.Isolation.Probes;

// Lo personal del técnico de B: su biblioteca de ejercicios, su planificador y sus títulos. Las rutas son de «mis cosas»,
// pero llevan el identificador de lo suyo: ninguna otra cuenta puede usarlas con eso.
internal static class CoachProbes
{
    private const string Mine = "/api/coaches/me";

    private static readonly IReadOnlyList<Actor> Everyone = [Actor.Anonymous, Actor.ClubA, Actor.CoachA, Actor.PlayerA, Actor.ClubB, Actor.PlayerB];

    private static object Exercise => new { name = "Presión de B", type = "Physical", durationMinutes = 20, description = (string?)null, material = (string?)null };

    private static object Session => new
    {
        kind = "Preseason",
        title = "Sesión de B",
        startsAt = Dates.At(10, 19),
        durationMinutes = 75,
        location = (string?)null,
        notes = (string?)null,
        items = (object?)null,
    };

    private static object Qualification => new
    {
        kind = "CoachingLicense",
        title = "UEFA B de B",
        institution = "Escuela de las pruebas",
        startYear = 2020,
        endYear = 2021,
        inProgress = false,
        details = (string?)null,
        isPublic = false,
        showsDocument = false,
    };

    public static IEnumerable<Probe> All =>
    [
        Post("CreateExercise", Actor.CoachB, w => $"/api/squads/{w.B.SquadId}/exercises", _ => new { name = "Rondo para copiar", type = "Technical", durationMinutes = 10 })
            .Creates("squadExercise", json => Item(json, "name", "Rondo para copiar")) with { Strangers = [] },
        Post("CreateMyExercise", Actor.CoachB, _ => $"{Mine}/exercises", _ => Exercise)
            .Creates("myExercise", json => Item(json, "name", "Presión de B")) with { Strangers = [Actor.Anonymous] },
        Post("PlanSession", Actor.CoachB, _ => $"{Mine}/planner", _ => Session)
            .Creates("plannedSession") with { Strangers = [Actor.Anonymous] },
        Post("AddMyQualification", Actor.CoachB, _ => $"{Mine}/qualifications", _ => Qualification)
            .Creates("qualification", json => Item(json, "title", "UEFA B de B")) with { Strangers = [Actor.Anonymous] },
        Upload("UploadMyQualificationDocument", Actor.CoachB, HttpMethod.Put, w => $"{Mine}/qualifications/{w["qualification"]}/document", SampleFile.Pdf)
            .Prepares() with { Strangers = Everyone },

        Get("GetPlannedSession", Actor.CoachB, w => $"{Mine}/planner/{w["plannedSession"]}") with { Strangers = Everyone },
        Get("GetQualificationDocument", Actor.CoachB, w => $"/api/coaches/{w.B.CoachId}/qualifications/{w["qualification"]}/document") with { Strangers = Everyone },

        Put("UpdateMyExercise", Actor.CoachB, w => $"{Mine}/exercises/{w["myExercise"]}", _ => Exercise) with { Strangers = Everyone },
        Post("CopySquadExercisesToMine", Actor.CoachB, _ => $"{Mine}/exercises/copy-from-squad", w => new { squadId = w.B.SquadId, exerciseIds = new[] { w["squadExercise"] } }),
        Post("CopyMyExercisesToSquad", Actor.CoachB, _ => $"{Mine}/exercises/copy-to-squad", w => new { squadId = w.B.SquadId, exerciseIds = new[] { w["myExercise"] } }),
        Put("UpdatePlannedSession", Actor.CoachB, w => $"{Mine}/planner/{w["plannedSession"]}", _ => Session) with { Strangers = Everyone },
        Put("SetPlannedSessionItems", Actor.CoachB, w => $"{Mine}/planner/{w["plannedSession"]}/items", w => new
        {
            items = new[] { new { exerciseId = w["myExercise"], name = "Presión de B", type = "Physical", durationMinutes = 20, notes = (string?)null } },
        }) with { Strangers = Everyone },
        Put("UpdateMyQualification", Actor.CoachB, w => $"{Mine}/qualifications/{w["qualification"]}", _ => Qualification) with { Strangers = Everyone },

        Delete("DeleteMyQualificationDocument", Actor.CoachB, w => $"{Mine}/qualifications/{w["qualification"]}/document") with { Strangers = Everyone },
        Delete("DeleteMyQualification", Actor.CoachB, w => $"{Mine}/qualifications/{w["qualification"]}") with { Strangers = Everyone },
        Delete("DeletePlannedSession", Actor.CoachB, w => $"{Mine}/planner/{w["plannedSession"]}") with { Strangers = Everyone },
        Delete("DeleteMyExercise", Actor.CoachB, w => $"{Mine}/exercises/{w["myExercise"]}") with { Strangers = Everyone },
    ];
}
