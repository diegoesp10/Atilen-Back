using System.Globalization;
using Atilen.Application.Abstractions.Email;
using Atilen.Application.Common.Email;
using Atilen.Domain.Common;
using static Atilen.Application.Common.Email.EmailLayout;

namespace Atilen.Application.Backups;

// El aviso al administrador cuando falla una copia de seguridad o su prueba de restauración: qué ha fallado, cuándo y
// por qué, con el enlace a /jobs, donde está todo. Texto y HTML dicen lo mismo, con el diseño de todos los correos.
internal static class BackupEmails
{
    private static readonly CultureInfo Spanish = CultureInfo.GetCultureInfo("es-ES");

    // Los errores que caben en el correo; el resto, en /jobs.
    private const int MaxErrors = 5;

    private const string Footer = "Te escribimos porque esta dirección recibe los avisos de las copias de seguridad de Atilen.";

    public static EmailMessage Failed(string to, BackupFailureKind kind, DateTimeOffset at, IReadOnlyList<string> errors, string jobsLink)
    {
        var (subject, heading, consequence) = kind switch
        {
            BackupFailureKind.RestoreTest => (
                "Atilen: la prueba de restauración de la copia ha fallado",
                "La última copia no se ha podido restaurar",
                "Mientras no se arregle, no hay garantía de que las copias guardadas sirvan para recuperar los datos."),
            _ => (
                "Atilen: la copia de seguridad ha fallado",
                "La copia de seguridad ha fallado",
                "Mientras no se arregle, lo que entre nuevo en la app no tiene copia fuera del servidor."),
        };
        var when = $"Ha fallado el {SpainTime.Local(at).ToString("d 'de' MMMM 'a las' HH:mm", Spanish)} (hora de España).";
        var shown = errors.Take(MaxErrors).ToList();
        var more = errors.Count > MaxErrors ? $"Y {errors.Count - MaxErrors} más en la página de trabajos." : null;

        var text = Lines([
            "Hola:", "",
            when, "",
            .. shown.Select(error => $"- {error}"),
            .. more is null ? Array.Empty<string>() : [more],
            "",
            consequence, "",
            "Todo el detalle está en la página de trabajos:", jobsLink, "",
            "Atilen"]);

        var html = Page(new EmailPage(subject, consequence, "Copias de seguridad", heading, Footer),
            Paragraph("Hola:"),
            Paragraph(Escape(when)),
            Note(string.Join("<br>", shown.Select(Escape)) + (more is null ? "" : $"<br>{Escape(more)}"), NoteTone.Warning),
            Paragraph(Escape(consequence)),
            Button(jobsLink, "Ver los trabajos"),
            LinkFallback(jobsLink));

        return new EmailMessage(to, subject, text, html);
    }
}
