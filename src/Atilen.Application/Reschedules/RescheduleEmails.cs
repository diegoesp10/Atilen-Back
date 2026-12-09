using System.Globalization;
using Atilen.Application.Abstractions.Email;
using Atilen.Application.Common.Email;
using Atilen.Application.Federations;
using Atilen.Domain.Common;
using Atilen.Domain.Federations;
using Atilen.Domain.Matches;
using Atilen.Domain.Reschedules;
using Atilen.Domain.Squads;
using Atilen.Domain.Teams;

namespace Atilen.Application.Reschedules;

// El correo del acuerdo: a la federación (las respuestas van a los dos clubes) y su copia a cada club. Lleva los hechos (el
// partido, la fecha que tenía, la acordada y quién la propuso y la aceptó), nunca los mensajes que se han escrito los
// clubes. Texto y HTML dicen lo mismo; el HTML, con el diseño de todos los correos (EmailLayout).
internal static class RescheduleEmails
{
    private static readonly CultureInfo Spanish = CultureInfo.GetCultureInfo("es-ES");

    private const string Agreed = "Fecha y hora acordadas";

    public static string When(DateTimeOffset at) => SpainTime.Local(at).ToString("dddd d 'de' MMMM 'a las' HH:mm", Spanish);

    public static EmailMessage Agreement(
        MatchReschedule r, Match match, IReadOnlyDictionary<Guid, Team> teamMap, MatchFederation federation, FederationContact contact,
        IReadOnlyList<string> replyTo)
    {
        var home = RescheduleView.Name(match.HomeTeamId, teamMap);
        var away = RescheduleView.Name(match.AwayTeamId, teamMap);
        var proposal = r.Entries.Where(e => e.Kind == RescheduleEntryKind.Proposal).MaxBy(e => e.Sequence);
        var accepted = r.Entries.Where(e => e.Kind == RescheduleEntryKind.Accepted).MaxBy(e => e.Sequence);

        var rows = new List<(string Label, string Value)>
        {
            ("Competición", federation.CompetitionName ?? "—"),
            ("Jornada", match.Matchday.ToString(Spanish)),
            ("Partido", $"{home} - {away}"),
            ("Campo", string.IsNullOrWhiteSpace(match.Venue) ? "El del equipo local" : match.Venue!),
            ("Fecha y hora actuales", match.Status == MatchStatus.Postponed ? $"Aplazado (estaba el {When(r.OriginalKickoffAt)})" : When(r.OriginalKickoffAt)),
            (Agreed, r.AgreedKickoffAt is { } at ? When(at) : "—"),
            ("Lo propuso", Signer(proposal, teamMap)),
            ("Lo aceptó", Signer(accepted, teamMap)),
        };
        return Render(contact.Email, home, away, match.Matchday, contact.Name ?? "Federación", rows, replyTo);
    }

    // El mismo correo con un partido inventado, para la prueba del administrador.
    public static EmailMessage Sample(string to, DateTimeOffset now)
    {
        var today = SpainTime.Today(now);
        DateTimeOffset At(int days, int hour)
        {
            var local = today.AddDays(days).ToDateTime(new TimeOnly(hour, 0));
            return new DateTimeOffset(local, SpainTime.Zone.GetUtcOffset(local));
        }
        var current = At(9, 17);
        var agreed = At(10, 11);
        var rows = new List<(string Label, string Value)>
        {
            ("Competición", "Liga de ejemplo"),
            ("Jornada", "12"),
            ("Partido", "CD Ejemplo - UD Muestra"),
            ("Campo", "Campo municipal de ejemplo"),
            ("Fecha y hora actuales", When(current)),
            (Agreed, When(agreed)),
            ("Lo propuso", $"CD Ejemplo: la cuenta del club, el {When(now.AddDays(-2))}"),
            ("Lo aceptó", $"UD Muestra: Ana Pérez, entrenador, el {When(now.AddDays(-1))}"),
        };
        return Render(to, "CD Ejemplo", "UD Muestra", 12, "Federación de ejemplo", rows, []);
    }

    // La copia para un club: lo mismo que ha recibido la federación, con un aviso delante que lo dice.
    public static EmailMessage Copy(EmailMessage agreement, string to, string federationEmail)
    {
        var note = $"Copia del acuerdo de cambio de horario que Atilen ha enviado a la federación ({federationEmail}). Si la federación responde, su respuesta os llegará directamente.";
        var html = agreement.Html.Replace(EmailLayout.NoteSlot, EmailLayout.Note(EmailLayout.Escape(note), NoteTone.Neutral));
        return new EmailMessage(to, "Copia · " + agreement.Subject, note + "\n\n" + agreement.Text, html);
    }

    private static EmailMessage Render(
        string to, string home, string away, int matchday, string addressee, IReadOnlyList<(string Label, string Value)> rows,
        IReadOnlyList<string> replyTo)
    {
        var subject = $"Solicitud de cambio de horario: {home} - {away} (jornada {matchday})";
        var intro = "Los dos clubes del partido han acordado en Atilen jugarlo en otra fecha y hora, y piden a la federación que lo cambie en el calendario de la competición.";
        var reply = replyTo.Count > 0
            ? $"Para cualquier duda, responded a este correo: la respuesta llega a los dos clubes ({string.Join(", ", replyTo)})."
            : "Para cualquier duda, contactad con los dos clubes.";
        var agreed = rows.FirstOrDefault(row => row.Label == Agreed).Value ?? "—";

        var text = string.Join("\n",
            new[] { $"A la atención de: {addressee}", "", intro, "" }
                .Concat(rows.Select(row => $"{row.Label}: {row.Value}"))
                .Concat(["", reply, "", "Atilen"]));
        var html = EmailLayout.Page(
            new EmailPage(subject, $"{home} - {away}: {agreed}.", "Cambio de horario", $"{home} - {away}",
                "Este correo lo manda Atilen en nombre de los dos clubes, que lo han acordado en la app."),
            EmailLayout.Paragraph($"A la atención de: <strong style=\"color:#101828\">{EmailLayout.Escape(addressee)}</strong>"),
            EmailLayout.Paragraph(EmailLayout.Escape(intro)),
            EmailLayout.Facts(rows, Agreed),
            EmailLayout.Note(EmailLayout.Escape(reply)));

        return new EmailMessage(to, subject, text, html, replyTo.Count > 0 ? replyTo : null);
    }

    private static string Signer(RescheduleEntry? entry, IReadOnlyDictionary<Guid, Team> teamMap)
    {
        if (entry is null) return "—";
        var team = entry.TeamId is { } t ? RescheduleView.Name(t, teamMap) : "";
        // El club solo se nombra si no se llama como el equipo (un filial, por ejemplo): si no, se repetiría.
        var who = entry.ClubId is null ? $"{entry.AuthorName}, {RoleLabel(entry.AuthorStaffRole).ToLowerInvariant()}"
            : entry.AuthorName == team ? "la cuenta del club" : $"la cuenta del club ({entry.AuthorName})";
        return $"{team}: {who}, el {When(entry.CreatedAt)}";
    }

    public static string RoleLabel(StaffRole? role) => role switch
    {
        StaffRole.HeadCoach => "Entrenador",
        StaffRole.AssistantCoach => "Segundo entrenador",
        StaffRole.Delegate => "Delegado",
        StaffRole.Physio => "Fisio",
        StaffRole.Analyst => "Analista",
        _ => "Cuerpo técnico",
    };
}
