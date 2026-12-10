using static Atilen.Api.Tests.Isolation.Probe;

namespace Atilen.Api.Tests.Isolation.Probes;

// Lo de un partido que solo es de sus equipos: valorar al árbitro, pedir un cambio de horario y ver sus vídeos. Ninguna
// cuenta del club A es parte de los partidos de B; los cambios de horario se piden en el partido de B contra C, que
// responde el club C.
internal static class MatchProbes
{
    private static string Played(World w) => $"/api/matches/{w.B.PlayedMatchId}";

    private static string Upcoming(World w) => $"/api/matches/{w.DerbyMatchId}/reschedule";

    private static string Reschedule(World w) => $"{Upcoming(w)}/{w["reschedule"]}";

    public static IEnumerable<Probe> All =>
    [
        Post("OpenMatchReschedule", Actor.CoachB, Upcoming, _ => new { kickoffAt = Dates.At(5, 17), message = "¿Lo pasamos al viernes?" })
            .Creates("reschedule", json => json.GetProperty("active")),

        Get("ListMatchVideos", Actor.CoachB, w => $"{Played(w)}/videos").Shows(w => w.B.VideoId.ToString()),
        Get("GetMatchReschedule", Actor.CoachB, Upcoming),
        Get("GetMatchRescheduleStamp", Actor.CoachB, w => $"{Upcoming(w)}/stamp"),

        Put("RateReferee", Actor.CoachB, w => $"{Played(w)}/officials/{w.B.RefereeId}/rating", _ => new { score = 7, comment = (string?)null, confirmed = true }),
        Post("AttachRefereeRatingClips", Actor.CoachB, w => $"{Played(w)}/officials/{w.B.RefereeId}/rating/clips", w => new
        {
            clips = new[] { new { videoId = w.B.VideoId, startSeconds = 600m, endSeconds = 615m, verdict = "Right", call = "Foul" } },
            confirmed = true,
        }),
        // Ya ha valorado al único árbitro: no le queda nadie por quien decir que no vota.
        Post("NoVoteMatchOfficials", Actor.CoachB, w => $"{Played(w)}/officials/no-vote", _ => new { confirmed = true })
            .OwnerStopsAt("referee.nothing_to_vote"),
        Post("SayMatchReschedule", Actor.CoachB, w => $"{Reschedule(w)}/messages", _ => new { text = "Nos viene mejor" }),
        Post("ProposeMatchReschedule", Actor.CoachB, w => $"{Reschedule(w)}/proposals", _ => new { kickoffAt = Dates.At(5, 19), message = (string?)null }),
        // Sin acuerdo de los dos equipos no hay nada que mandar a la federación ni que cancelar de lo mandado, y una propuesta
        // que no es la última no se acepta: el dueño llega hasta esas reglas.
        Post("SendMatchReschedule", Actor.CoachB, w => $"{Reschedule(w)}/send")
            .OwnerStopsAt("reschedule.not_agreed"),
        Post("MarkMatchReschedulePresented", Actor.CoachB, w => $"{Reschedule(w)}/presented")
            .OwnerStopsAt("reschedule.not_agreed"),
        Post("AcceptMatchReschedule", Actor.CoachB, w => $"{Reschedule(w)}/accept", _ => new { proposalId = Guid.NewGuid(), confirmed = true })
            .OwnerStopsAt("reschedule.proposal_changed"),
        Post("EndMatchReschedule", Actor.CoachB, w => $"{Reschedule(w)}/end", _ => new { message = (string?)null }),
        Post("CancelMatchReschedule", Actor.CoachB, w => $"{Reschedule(w)}/cancel", _ => new { message = (string?)null, confirmed = true })
            .OwnerStopsAt("reschedule.not_agreed"),
    ];
}
