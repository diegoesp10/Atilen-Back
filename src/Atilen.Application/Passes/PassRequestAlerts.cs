using System.Globalization;
using Atilen.Domain.Alerts;
using Atilen.Domain.Clubs;
using Atilen.Domain.Coaches;
using Atilen.Domain.Common;
using Atilen.Domain.Matches;
using Atilen.Domain.Passes;
using Atilen.Domain.Players;
using Atilen.Domain.Teams;

namespace Atilen.Application.Passes;

internal static class PassRequestAlerts
{
    private static readonly CultureInfo Spanish = CultureInfo.GetCultureInfo("es-ES");

    public static string Key(Guid requestId) => $"pass-request:{requestId}";

    public static async Task ResolveAsync(MatchPassRequest request, IAlertStore alerts, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var key = Key(request.Id);
        foreach (var alert in (await alerts.GetOpenByKeyPrefixAsync(key, [], [], request.ClubId, cancellationToken)).Where(a => a.Key == key))
            alert.Resolve(now);
    }

    public static string Contents(bool sheet, bool video) =>
        sheet && video ? "el acta interna y el vídeo" : sheet ? "el acta interna" : "el vídeo";

    // Hasta qué día (hora de España) se puede canjear el pase.
    public static string Until(MatchPass pass) => SpainTime.Local(pass.ExpiresAt).ToString("dd/MM/yyyy", Spanish);

    public static string AnswerKey(Guid requestId) => $"pass-answer:{requestId}";

    // La respuesta del club, en la campanita de quien pidió el acceso: la de su cuenta de jugador, de técnico o de club,
    // tenga club o no. Sin ninguna de las tres (el administrador) no hay aviso. Con el pase (aceptada), lo que da de
    // verdad, que puede ser menos de lo pedido, y hasta cuándo se canjea.
    public static async Task AnswerAsync(
        MatchPassRequest request, MatchPass? pass, Club club, IMatchStore matches, ITeamStore teams, IPlayerStore players,
        ICoachStore coaches, IClubStore clubs, IAlertStore alerts, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var fixture = await FixtureAsync(request.MatchId, matches, teams, cancellationToken);
        var (title, message) = pass is null
            ? ("Solicitud de acceso rechazada", $"{club.Name} ha rechazado tu solicitud para ver {Contents(request.WantsSheet, request.WantsVideo)} del {fixture}.")
            : ("Solicitud de acceso aceptada", Granted(pass, club, fixture));

        // Aceptada, a «Por canjear», donde está el pase; rechazada, a sus solicitudes.
        var link = pass is null ? "/mis-pases?tab=solicitudes" : "/mis-pases?tab=por-canjear";
        var key = AnswerKey(request.Id);
        var userId = request.RequesterUserId;
        var alert = await players.GetByUserIdAsync(userId, cancellationToken) is { } player
            ? Alert.ForPlayer(player.Id, AlertKind.PassRequestAnswered, key, title, message, link, null, now)
            : await coaches.GetByUserIdAsync(userId, cancellationToken) is { } coach
                ? Alert.ForCoach(coach.Id, AlertKind.PassRequestAnswered, key, title, message, link, null, now)
                : await clubs.GetByUserIdAsync(userId, cancellationToken) is { } requester
                    ? Alert.ForClub(requester.Id, AlertKind.PassRequestAnswered, key, title, message, link, null, now)
                    : null;
        if (alert is not null) alerts.Add(alert);
    }

    private static string Granted(MatchPass pass, Club club, string fixture)
    {
        var contents = Contents(pass.IncludesSheet, pass.IncludesVideo);
        var until = Until(pass);
        return pass.IsFree
            ? $"{club.Name} acepta tu solicitud: puedes ver {contents} del {fixture}. Canjea el pase en «Mis pases», en «Por canjear», hasta el {until}."
            : $"{club.Name} acepta tu solicitud: puedes ver {contents} del {fixture} por {PassLedger.Money(pass.PriceCents, pass.Currency)}, que se paga al canjear el pase en «Mis pases», en «Por canjear» (hasta el {until}).";
    }

    private static async Task<string> FixtureAsync(Guid matchId, IMatchStore matches, ITeamStore teams, CancellationToken cancellationToken)
    {
        if (await matches.GetByIdAsync(matchId, cancellationToken) is not { } match) return "partido";
        var teamMap = await PassContext.TeamsOfAsync([match], teams, cancellationToken);
        return $"{teamMap.GetValueOrDefault(match.HomeTeamId)?.Name} - {teamMap.GetValueOrDefault(match.AwayTeamId)?.Name}";
    }
}
