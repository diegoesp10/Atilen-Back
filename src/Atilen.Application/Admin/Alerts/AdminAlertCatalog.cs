using Atilen.Application.Abstractions.Alerts;
using Atilen.Application.Jobs;
using Atilen.Domain.Common;
using Atilen.Domain.Pilot;

namespace Atilen.Application.Admin.Alerts;

// Los avisos al administrador que manda la app, con sus textos: un trabajo que falla, un evento de la pasarela que no se
// ha podido aplicar, un cobro rechazado y una solicitud de piloto. Cada uno lleva a su apartado de /jobs (?apartado=...).
public static class AdminAlertCatalog
{
    public const string JobsPath = "/jobs";
    public const string LicensesPath = "/jobs?apartado=licenses";
    public const string InvitationsPath = "/jobs?apartado=invitations";

    private const string JobKicker = "Trabajos";
    private const string PaymentsKicker = "Licencias y cobros";
    private const string PilotKicker = "Solicitudes de piloto";

    public static string JobKey(string job) => $"job:{job}";

    public static string PilotKey(Guid request) => $"pilot-request:{request}";

    // Un trabajo terminado con errores (partial) o que no ha podido acabar (failed). Las copias dicen además qué supone.
    public static AdminAlert JobFailed(string job, string title, string status, IReadOnlyList<string> errors)
    {
        var failed = status == JobRunStatus.Failed;
        var (subject, heading, consequence) = job switch
        {
            JobNames.Backup => (
                "Atilen: la copia de seguridad ha fallado",
                "La copia de seguridad ha fallado",
                "Mientras no se arregle, lo que entre nuevo en la app no tiene copia fuera del servidor."),
            JobNames.BackupRestoreTest => (
                "Atilen: la prueba de restauración de la copia ha fallado",
                "La última copia no se ha podido restaurar",
                "Mientras no se arregle, no hay garantía de que las copias guardadas sirvan para recuperar los datos."),
            _ when failed => (
                $"Atilen: ha fallado «{title}»",
                $"«{title}» no ha podido terminar",
                "Lo que hace este trabajo se queda sin hacer hasta que vuelva a ir bien."),
            _ => (
                $"Atilen: «{title}» ha terminado con errores",
                $"«{title}» ha terminado con errores",
                "Lo demás se ha hecho; lo que dicen los errores, no."),
        };
        return new AdminAlert(JobKey(job), subject, heading, consequence, errors, JobsPath, "Ver los trabajos", JobKicker);
    }

    // Un evento de la pasarela que ha agotado sus reintentos: lo que decía (un cobro, una baja) no se ha aplicado.
    public static AdminAlert PaymentEventFailed(Guid id, string provider, string type, int attempts, string? error) => new(
        $"payment-event:{id}",
        "Atilen: un aviso de la pasarela de pago no se ha podido aplicar",
        "Un aviso de la pasarela de pago no se ha podido aplicar",
        $"Tras {attempts} intentos, «{type}» de {provider} sigue sin aplicarse a su licencia. Se puede reintentar desde «Licencias y cobros».",
        error is null ? [] : [error],
        LicensesPath, "Ver los cobros", PaymentsKicker);

    // La pasarela ha rechazado el cobro de una licencia (una renovación o un cambio a mitad de periodo).
    public static AdminAlert LicensePaymentFailed(string reference, string holder, string summary, DateTimeOffset? nextAttemptAt) => new(
        $"license-payment:{reference}",
        $"Atilen: cobro rechazado a {holder}",
        "La pasarela ha rechazado un cobro",
        nextAttemptAt is { } next
            ? $"La pasarela lo volverá a intentar el {SpainTime.Local(next):dd/MM 'a las' HH:mm}; si sigue sin cobrarse, la licencia pasa a los días de cortesía."
            : "La pasarela no lo va a intentar más: la licencia pasa a los días de cortesía y, si no se paga, se queda sin pagar.",
        [$"{holder}: {summary}"],
        LicensesPath, "Ver los cobros", PaymentsKicker);

    // Un club pide probar Atilen desde /piloto: sus datos para contestarle, y la solicitud en «Clubes e invitaciones».
    public static AdminAlert PilotRequested(PilotRequest request) => new(
        PilotKey(request.Id),
        $"Atilen: {request.ClubName} pide probar Atilen",
        $"{request.ClubName} pide probar Atilen",
        "Contéstale y, si encaja, créale la invitación desde la solicitud.",
        [
            $"Club: {request.ClubName}",
            $"Contacto: {request.ContactName}{(request.Role is { } role ? $" ({role})" : "")}",
            $"Correo: {request.Email}",
            .. request.Phone is { } phone ? [$"Teléfono: {phone}"] : Array.Empty<string>(),
            .. request.Teams is { } teams ? [$"Equipos: {teams}"] : Array.Empty<string>(),
            .. request.Message is { } message ? [$"Mensaje: {message}"] : Array.Empty<string>(),
        ],
        InvitationsPath, "Ver la solicitud", PilotKicker, Warning: false);
}
