using static Atilen.Api.Tests.Isolation.Probe;

namespace Atilen.Api.Tests.Isolation.Probes;

// Las lesiones de la plantilla del club B, sus informes médicos y las propuestas que salen de las crónicas.
internal static class InjuryProbes
{
    private const string Reason = "Lesión de B";

    private static string Squad(World w) => $"/api/squads/{w.B.SquadId}";

    private static string Injury(World w) => $"{Squad(w)}/injuries/{w["injury"]}";

    private static object Request(World w) => new
    {
        squadPlayerId = w.B.SquadPlayerId,
        type = "Meniscus",
        side = "Left",
        reason = Reason,
        startedOn = Dates.Day(-2),
        expectedReturnOn = Dates.Day(5),
    };

    public static IEnumerable<Probe> All =>
    [
        Post("RecordInjury", Actor.CoachB, w => $"{Squad(w)}/injuries", Request)
            .Creates("injury", json => Item(json, "reason", Reason)),
        Upload("UploadInjuryDocument", Actor.CoachB, HttpMethod.Post, w => $"{Injury(w)}/documents", SampleFile.Pdf, ("kind", "MedicalReport"), ("note", "Informe de B"))
            .Creates("injuryDocument", json => Item(json, "reason", Reason).GetProperty("documents")[0]),

        Get("ListSquadInjuries", Actor.CoachB, w => $"{Squad(w)}/injuries"),
        Get("GetPlayerInjuryHistory", Actor.CoachB, w => $"{Squad(w)}/players/{w.B.SquadPlayerId}/injuries"),
        Get("ListInjuryProposals", Actor.CoachB, w => $"{Squad(w)}/injury-proposals"),
        Get("ListMatchInjuries", Actor.CoachB, w => $"{Squad(w)}/matches/{w.B.PlayedMatchId}/injuries"),
        Get("ListInjuryOccasions", Actor.CoachB, w => $"{Squad(w)}/injury-occasions"),
        Get("GetInjuryDocument", Actor.CoachB, w => $"{Injury(w)}/documents/{w["injuryDocument"]}"),

        Put("UpdateInjury", Actor.CoachB, Injury, Request),
        Post("CloseInjury", Actor.CoachB, w => $"{Injury(w)}/close", _ => new { returnedOn = Dates.Day(0) }),
        Post("ReopenInjury", Actor.CoachB, w => $"{Injury(w)}/reopen"),
        Post("CloseInjury", Actor.CoachB, w => $"{Injury(w)}/close", _ => new { returnedOn = Dates.Day(0) }) with { Strangers = [] },
        Post("RecordInjuryRelapse", Actor.CoachB, w => $"{Injury(w)}/relapse", _ => new { startedOn = Dates.Day(0), expectedReturnOn = Dates.Day(7), reason = "Recaída de B" }),
        Post("DismissInjuryProposal", Actor.CoachB, w => $"{Squad(w)}/injury-proposals/{w.B.InjuryProposalId}/dismiss"),

        Delete("DeleteInjuryDocument", Actor.CoachB, w => $"{Injury(w)}/documents/{w["injuryDocument"]}"),
        Delete("DeleteInjury", Actor.CoachB, Injury),
    ];
}
