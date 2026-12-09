using Atilen.Domain.Alerts;
using Atilen.Domain.Common;
using Atilen.Domain.Matches;
using Atilen.Domain.Passes;
using Atilen.Domain.Teams;

namespace Atilen.Application.Passes;

// El aviso a la cuenta a la que mandan un pase sin pedirlo: le espera en «Mis pases», en «Por canjear». Deja de tener
// sentido (se resuelve) cuando lo canjea o cuando se lo retiran.
internal static class PassSentAlerts
{
    public static string Key(Guid passId) => $"pass-sent:{passId}";

    public static Alert For(MatchPass pass, PassRecipient recipient, string giver, string fixture, DateTimeOffset now)
    {
        var contents = PassRequestAlerts.Contents(pass.IncludesSheet, pass.IncludesVideo);
        var until = SpainTime.Local(pass.ExpiresAt).ToString("dd/MM/yyyy");
        var message = pass.IsFree
            ? $"{giver} te manda un pase para ver {contents} del {fixture}. Canjéalo en «Mis pases», en «Por canjear», hasta el {until}."
            : $"{giver} te manda un pase para ver {contents} del {fixture} por {PassLedger.Money(pass.PriceCents, pass.Currency)}, que se paga al canjearlo en «Mis pases», en «Por canjear» (hasta el {until}).";
        const string title = "Te han mandado un pase";
        const string link = "/mis-pases?tab=por-canjear";

        return recipient.Kind switch
        {
            PassRecipientKind.Club => Alert.ForClub(recipient.Id, AlertKind.PassReceived, Key(pass.Id), title, message, link, null, now),
            PassRecipientKind.Coach => Alert.ForCoach(recipient.Id, AlertKind.PassReceived, Key(pass.Id), title, message, link, null, now),
            _ => Alert.ForPlayer(recipient.Id, AlertKind.PassReceived, Key(pass.Id), title, message, link, null, now),
        };
    }

    // Solo los mandados a una cuenta (los de una solicitud tienen su propio aviso, el de la respuesta del club).
    public static async Task<bool> ResolveAsync(MatchPass pass, IAlertStore alerts, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (pass.ForUserId is null || pass.RequestId is not null) return false;

        var key = Key(pass.Id);
        var open = (await alerts.GetAllByKeyPrefixAsync(key, cancellationToken)).Where(a => a.Key == key && !a.IsResolved).ToList();
        foreach (var alert in open) alert.Resolve(now);
        return open.Count > 0;
    }

    public static async Task<string> FixtureAsync(Match match, ITeamStore teams, CancellationToken cancellationToken)
    {
        var teamMap = await PassContext.TeamsOfAsync([match], teams, cancellationToken);
        return $"{teamMap.GetValueOrDefault(match.HomeTeamId)?.Name} - {teamMap.GetValueOrDefault(match.AwayTeamId)?.Name}";
    }
}
