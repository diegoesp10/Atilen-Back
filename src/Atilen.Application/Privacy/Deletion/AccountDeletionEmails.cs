using System.Globalization;
using Atilen.Application.Abstractions.Email;
using Atilen.Application.Common.Email;
using Atilen.Domain.Common;
using static Atilen.Application.Common.Email.EmailLayout;

namespace Atilen.Application.Privacy.Deletion;

// Los correos de la baja: al pedirla (con hasta cuándo se puede cancelar), al cancelarla y al cumplirse.
internal static class AccountDeletionEmails
{
    public const string LoginPath = "/login";

    private static readonly CultureInfo Spanish = CultureInfo.GetCultureInfo("es-ES");

    private const string AccountFooter = "Te escribimos porque esta dirección tiene una cuenta en Atilen.";

    public static string Day(DateTimeOffset at) => SpainTime.Local(at).ToString("d 'de' MMMM 'de' yyyy", Spanish);

    public static EmailMessage Requested(string to, DateTimeOffset dueAt, string loginLink)
    {
        const string subject = "Has pedido darte de baja en Atilen";
        var asked = "Hemos recibido la baja de tu cuenta de Atilen: desde ahora no se puede usar y se han cerrado todas sus sesiones.";
        var when = $"El {Day(dueAt)} se borrará con sus datos, salvo lo que la ley nos obliga a guardar (las compras y los pagos), que queda bloqueado.";
        var cancel = "Si cambias de idea antes, entra con tu email y tu contraseña y pulsa «Cancelar la baja»: la cuenta vuelve a estar como antes.";
        var notYou = "Si no la has pedido tú, alguien ha podido usar tu sesión: entra cuanto antes, cancela la baja y cambia la contraseña.";

        var text = Lines(
            "Hola:", "",
            asked, "",
            when, "",
            cancel, loginLink, "",
            notYou, "",
            "Atilen");

        var html = Page(new EmailPage(subject, when, "Tu cuenta", "Baja pedida", AccountFooter),
            Paragraph("Hola:"),
            Paragraph(Escape(asked)),
            Note(Escape(when)),
            Paragraph(Escape(cancel)),
            Button(loginLink, "Entrar en Atilen"),
            Note(Escape(notYou), NoteTone.Warning));

        return new EmailMessage(to, subject, text, html);
    }

    public static EmailMessage Cancelled(string to)
    {
        const string subject = "Has cancelado la baja en Atilen";
        var done = "Has cancelado la baja de tu cuenta de Atilen: sigue como estaba y ya puedes usarla.";
        var renewal = "Si tenías una licencia, su renovación se canceló al pedir la baja: si quieres que siga renovándose, reanúdala en «Mi suscripción».";
        var notYou = "Si no has sido tú, cambia la contraseña cuanto antes.";

        var text = Lines("Hola:", "", done, "", renewal, "", notYou, "", "Atilen");
        var html = Page(new EmailPage(subject, done, "Tu cuenta", "Baja cancelada", AccountFooter),
            Paragraph("Hola:"),
            Paragraph(Escape(done)),
            Note(Escape(renewal), NoteTone.Neutral),
            Note(Escape(notYou), NoteTone.Warning));

        return new EmailMessage(to, subject, text, html);
    }

    public static EmailMessage Completed(string to)
    {
        const string subject = "Tu cuenta de Atilen se ha borrado";
        var done = "Se ha cumplido el plazo de la baja que pediste y tu cuenta de Atilen se ha borrado con sus datos. Este es el último correo que te mandamos.";
        var kept = "Solo guardamos, bloqueado y sin usarlo para nada más, lo que la ley nos obliga a conservar (las compras y los pagos) durante su plazo.";

        var text = Lines("Hola:", "", done, "", kept, "", "Atilen");
        var html = Page(new EmailPage(subject, done, "Tu cuenta", "Cuenta borrada", "Te escribimos porque esta dirección tenía una cuenta en Atilen."),
            Paragraph("Hola:"),
            Paragraph(Escape(done)),
            Note(Escape(kept), NoteTone.Neutral));

        return new EmailMessage(to, subject, text, html);
    }
}
