using System.Globalization;
using Atilen.Application.Abstractions.Email;
using Atilen.Application.Common.Email;
using Atilen.Domain.Common;
using static Atilen.Application.Common.Email.EmailLayout;

namespace Atilen.Application.Auth.Passkeys;

// El aviso de que la cuenta tiene un dispositivo nuevo para entrar con huella o cara: quien lo tenga entra sin la
// contraseña, así que su dueño tiene que saberlo aunque no lo haya hecho él.
internal static class PasskeyEmails
{
    public const string SettingsPath = "/configuracion";

    private static readonly CultureInfo Spanish = CultureInfo.GetCultureInfo("es-ES");

    private const string AccountFooter = "Te escribimos porque esta dirección tiene una cuenta en Atilen.";

    public static EmailMessage Added(string to, string device, DateTimeOffset at, string settingsLink)
    {
        const string subject = "Nuevo dispositivo para entrar en Atilen con huella o cara";
        var when = SpainTime.Local(at).ToString("d 'de' MMMM 'a las' HH:mm", Spanish);
        var added = $"El {when} (hora de España) se ha añadido «{device}» a tu cuenta de Atilen para entrar con la huella, la cara o el PIN del dispositivo, sin contraseña.";
        var you = "Si has sido tú, no tienes que hacer nada.";
        var notYou = "Si no has sido tú, quítalo cuanto antes en Configuración, en «Entrar con huella o cara», y cambia tu contraseña.";

        var text = Lines(
            "Hola:", "",
            added, "",
            you, "",
            notYou, settingsLink, "",
            "Atilen");

        var html = Page(new EmailPage(subject, you, "Seguridad de tu cuenta", "Nuevo dispositivo para entrar", AccountFooter),
            Paragraph("Hola:"),
            Paragraph(Escape(added)),
            Note(Escape(you)),
            Note(Escape(notYou), NoteTone.Warning),
            Button(settingsLink, "Revisar mis dispositivos"));

        return new EmailMessage(to, subject, text, html);
    }
}
