using Atilen.Application.Abstractions.Email;
using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Common;
using Atilen.Application.Federations;
using Atilen.Domain.Alerts;
using Atilen.Domain.Clubs;
using Atilen.Domain.Common;
using Atilen.Domain.Matches;
using Atilen.Domain.Reschedules;
using Atilen.Domain.Squads;
using Atilen.Domain.Teams;

namespace Atilen.Application.Reschedules;

public sealed record FederationMail(string To, IReadOnlyList<EmailMessage> Messages);

// Los avisos de la campanita (que salen también como notificación push) y el correo a la federación.
internal sealed class RescheduleNotices(
    IAlertStore alerts, IClubStore clubs, ISquadStore squads, ITeamStore teams, FederationDirectory federations,
    IAccountEmails emails, IEmailOutbox outbox, TimeProvider clock)
{
    public static string KeyPrefix(Guid rescheduleId) => $"reschedule:{rescheduleId}:";

    public static string Link(Guid matchId) => $"/partidos/{matchId}?tab=horario";

    private sealed record Recipient(Guid TeamId, Guid? ClubId, Guid? CoachId);

    // Avisa de una línea nueva: al otro equipo, de cada propuesta y cada mensaje; a los dos (menos a quien la escribió), de
    // lo demás. Lo anterior de esa solicitud queda resuelto (cada aviso nuevo sustituye al anterior), salvo con un mensaje,
    // que no contesta nada: entonces solo se sustituye el de quien lo recibe.
    public async Task RaiseAsync(MatchReschedule reschedule, Match match, RescheduleEntry entry, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var teamMap = (await teams.GetByIdsAsync([match.HomeTeamId, match.AwayTeamId], cancellationToken)).ToDictionary(t => t.Id);
        var onlyOther = entry.Kind is RescheduleEntryKind.Proposal or RescheduleEntryKind.Message && entry.TeamId is not null;
        var targetTeams = onlyOther ? new[] { reschedule.OtherTeam(entry.TeamId!.Value) } : new[] { reschedule.RequestedByTeamId, reschedule.RespondingTeamId };

        var recipients = new List<Recipient>();
        foreach (var teamId in targetTeams)
            recipients.AddRange(await RecipientsAsync(teamId, match, cancellationToken));
        recipients.RemoveAll(r => (r.ClubId is not null && r.ClubId == entry.ClubId) || (r.CoachId is not null && r.CoachId == entry.CoachId));

        var open = await alerts.GetAllByKeyPrefixAsync(KeyPrefix(reschedule.Id), cancellationToken);
        foreach (var alert in open.Where(a => !a.IsResolved))
            if (entry.Kind != RescheduleEntryKind.Message || recipients.Any(r => alert.IsFor(r.ClubId, null, r.CoachId)))
                alert.Resolve(now);

        var key = KeyPrefix(reschedule.Id) + now.UtcTicks;
        var dueOn = SpainTime.Today(reschedule.AgreedKickoffAt ?? match.KickoffAt);
        foreach (var recipient in recipients)
        {
            var (title, message) = Text(reschedule, match, entry, recipient.TeamId, teamMap);
            alerts.Add(recipient.ClubId is { } clubId
                ? Alert.ForClub(clubId, AlertKind.MatchReschedule, key, title, message, Link(match.Id), dueOn, now)
                : Alert.ForCoach(recipient.CoachId!.Value, AlertKind.MatchReschedule, key, title, message, Link(match.Id), dueOn, now));
        }
    }

    // El acuerdo para la federación (las respuestas van a los dos clubes) y una copia para cada club, listos para encolar
    // después de guardar; null si no se puede mandar: la liga sin correo de la federación o el envío de correo sin configurar.
    public async Task<FederationMail?> PrepareFederationMailAsync(MatchReschedule reschedule, Match match, CancellationToken cancellationToken)
    {
        if (!outbox.Available || reschedule.Status != RescheduleStatus.Agreed || reschedule.FederationSentAt is not null) return null;
        var federation = await federations.ForMatchAsync(match, cancellationToken);
        if (federation.Contact is not { } contact) return null;

        var teamMap = (await teams.GetByIdsAsync([match.HomeTeamId, match.AwayTeamId], cancellationToken)).ToDictionary(t => t.Id);
        var clubList = await clubs.GetByTeamsAsync([match.HomeTeamId, match.AwayTeamId], cancellationToken);
        var clubEmails = await emails.GetAsync(clubList.Select(c => c.UserId).ToList(), cancellationToken);
        var replyTo = clubEmails.Values.Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        var agreement = RescheduleEmails.Agreement(reschedule, match, teamMap, federation, contact, replyTo);
        return new FederationMail(contact.Email, [agreement, .. replyTo.Select(to => RescheduleEmails.Copy(agreement, to, contact.Email))]);
    }

    // Encola lo preparado (ya guardado el envío). false si la cola no lo admite (llena o sin configurar desde entonces).
    public bool Dispatch(FederationMail mail) => mail.Messages.Aggregate(true, (ok, message) => outbox.Enqueue(message) && ok);

    private async Task<IReadOnlyList<Recipient>> RecipientsAsync(Guid teamId, Match match, CancellationToken cancellationToken)
    {
        var result = new List<Recipient>();
        if (await squads.GetByTeamAndSeasonAsync(teamId, match.SeasonId, cancellationToken) is { } squad)
            result.AddRange(squad.StaffOn(SquadAccess.Today(clock)).Select(s => s.CoachId).Distinct().Select(c => new Recipient(teamId, null, c)));
        if (await clubs.GetByTeamAsync(teamId, cancellationToken) is { } club)
            result.Add(new Recipient(teamId, club.Id, null));
        return result;
    }

    private static (string Title, string Message) Text(
        MatchReschedule r, Match match, RescheduleEntry entry, Guid recipientTeam, IReadOnlyDictionary<Guid, Team> teamMap)
    {
        var fixture = $"{RescheduleView.Name(match.HomeTeamId, teamMap)} vs {RescheduleView.Name(match.AwayTeamId, teamMap)}";
        var by = entry.TeamId is { } t ? RescheduleView.Name(t, teamMap) : null;
        var mineActed = entry.TeamId == recipientTeam;
        var agreed = r.AgreedKickoffAt is { } a ? RescheduleEmails.When(a) : null;
        var sent = r.FederationSentAt is null ? " Falta presentarlo en la federación." : " Ya está enviado a la federación.";
        var pending = r.AwaitingTeamId == recipientTeam ? " Tienes una propuesta por contestar." : "";

        return entry.Kind switch
        {
            RescheduleEntryKind.Proposal when r.Entries.Count(e => e.Kind == RescheduleEntryKind.Proposal) == 1 => (
                $"{by} quiere cambiar el horario",
                $"{fixture}: propone jugarlo el {RescheduleEmails.When(entry.KickoffAt!.Value)}. Acéptalo, propón otra fecha y hora o recházalo."),
            RescheduleEntryKind.Proposal => (
                $"Otro horario para {fixture}",
                $"{by} propone jugarlo el {RescheduleEmails.When(entry.KickoffAt!.Value)}. Acéptalo, propón otra fecha y hora o recházalo."),
            RescheduleEntryKind.Message => (
                $"Mensaje de {by}",
                $"Te ha escrito sobre el cambio de horario de {fixture}.{pending}"),
            RescheduleEntryKind.Accepted => (
                "Cambio de horario acordado",
                $"{fixture} pasa al {agreed} si la federación lo aprueba.{sent}"),
            RescheduleEntryKind.Declined => (
                "Cambio de horario rechazado",
                mineActed ? $"Tu equipo ha rechazado el cambio de horario de {fixture}." : $"{by} ha rechazado el cambio de horario de {fixture}: se queda como estaba."),
            RescheduleEntryKind.Withdrawn => (
                "Cambio de horario retirado",
                mineActed ? $"Tu equipo ha retirado la solicitud de cambio de horario de {fixture}." : $"{by} ha retirado su solicitud de cambio de horario de {fixture}: se queda como estaba."),
            RescheduleEntryKind.Cancelled => (
                "Acuerdo de horario anulado",
                $"{by} ha anulado el acuerdo para jugar {fixture} el {agreed}. Si ya estaba en la federación, avisadla."),
            RescheduleEntryKind.SentToFederation => (
                "Acuerdo enviado a la federación",
                $"El acuerdo para jugar {fixture} el {agreed} ha salido por correo hacia la federación."),
            RescheduleEntryKind.MarkedSent => (
                "Acuerdo presentado en la federación",
                $"{by} ha presentado en la federación el acuerdo para jugar {fixture} el {agreed}."),
            RescheduleEntryKind.Applied => (
                "La federación ha cambiado el horario",
                $"{fixture} ya está en el calendario de la liga el {RescheduleEmails.When(match.KickoffAt)}."),
            _ => (
                "Cambio de horario sin aplicar",
                $"El cambio de horario de {fixture} se ha cerrado sin aplicarse: el partido ya empezó, se jugó, se canceló o pasó la hora acordada."),
        };
    }
}
