namespace Atilen.Application.Abstractions.Alerts;

// Un aviso al administrador: qué ha pasado, el detalle (los errores, los datos de la solicitud...) y la página de /jobs
// donde está todo. Key agrupa los avisos de lo mismo (un trabajo, un cobro, una solicitud) para no repetirlos.
public sealed record AdminAlert(
    string Key,
    string Subject,
    string Heading,
    string Lead,
    IReadOnlyList<string> Details,
    string LinkPath,
    string LinkLabel,
    string Kicker,
    bool Warning = true);

// Los avisos por correo al administrador (Alerts:Email). Con la misma clave, uno al día como mucho; Resolve la rearma
// (lo que ha vuelto a ir bien), y el siguiente fallo avisa en el momento. Sin dirección configurada no hace nada, y
// nunca lanza: un aviso que no sale no para lo que lo pide (queda en el log).
public interface IAdminAlerts
{
    Task RaiseAsync(AdminAlert alert, CancellationToken cancellationToken);

    Task ResolveAsync(string key, CancellationToken cancellationToken);
}
