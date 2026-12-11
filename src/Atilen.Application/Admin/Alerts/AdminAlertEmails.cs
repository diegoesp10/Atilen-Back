using System.Globalization;
using Atilen.Application.Abstractions.Alerts;
using Atilen.Application.Abstractions.Email;
using Atilen.Application.Common.Email;
using Atilen.Domain.Common;
using static Atilen.Application.Common.Email.EmailLayout;

namespace Atilen.Application.Admin.Alerts;

// El correo de un aviso al administrador: cuándo, qué ha pasado, el detalle y el enlace a su apartado de /jobs. Texto y
// HTML dicen lo mismo, con el diseño de todos los correos.
internal static class AdminAlertEmails
{
    private static readonly CultureInfo Spanish = CultureInfo.GetCultureInfo("es-ES");

    // Lo que cabe en el correo; el resto, en /jobs.
    private const int MaxDetails = 5;

    private const string Footer = "Te escribimos porque esta dirección recibe los avisos de administración de Atilen.";

    public static EmailMessage Build(string to, AdminAlert alert, DateTimeOffset at, string link)
    {
        var when = $"El {SpainTime.Local(at).ToString("d 'de' MMMM 'a las' HH:mm", Spanish)} (hora de España).";
        var shown = alert.Details.Take(MaxDetails).ToList();
        var more = alert.Details.Count > MaxDetails ? $"Y {alert.Details.Count - MaxDetails} más en la administración." : null;
        var details = shown.Concat(more is null ? [] : [more]).ToList();

        var text = Lines([
            "Hola:", "",
            when, "",
            .. details.Select(line => $"- {line}"),
            .. details.Count == 0 ? Array.Empty<string>() : [""],
            alert.Lead, "",
            "Todo el detalle está aquí:", link, "",
            "Atilen"]);

        var html = Page(new EmailPage(alert.Subject, alert.Lead, alert.Kicker, alert.Heading, Footer),
            Paragraph("Hola:"),
            Paragraph(Escape(when)),
            details.Count == 0 ? "" : Note(string.Join("<br>", details.Select(Escape)), alert.Warning ? NoteTone.Warning : NoteTone.Info),
            Paragraph(Escape(alert.Lead)),
            Button(link, alert.LinkLabel),
            LinkFallback(link));

        return new EmailMessage(to, alert.Subject, text, html);
    }
}
