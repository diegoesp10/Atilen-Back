using Atilen.Application.Auth;
using Atilen.Application.Privacy.Deletion;
using Atilen.Repository.Presence;
using Atilen.Repository.Privacy;

namespace Atilen.Api.Endpoints;

// Lo que cada cuenta puede hacer con sus propios datos (RGPD): descargarlos y darse de baja.
internal static class MyDataEndpoints
{
    public static IEndpointRouteBuilder MapMyDataEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/auth").WithTags("Mis datos").RequireAuthorization();

        group.MapGet("/data", async (HttpContext context, IMyDataRepository myData, CancellationToken ct) =>
            {
                var archive = await myData.ExportAsync(ct);
                context.Response.Headers.CacheControl = "no-store";
                return Results.File(archive.Content, "application/zip", archive.FileName);
            })
            .WithName("ExportMyData")
            .WithSummary("Descargar mis datos")
            .WithDescription("Club, cuerpo técnico o jugador (el administrador, 403). Un ZIP con datos.json (la cuenta, el perfil, la licencia y sus pagos, las plantillas, las lesiones y sus documentos, las titulaciones, los nombramientos, los pases, los cobros del club, el seguimiento, la biblioteca y la planificación, las jugadas destacadas y los vídeos subidos (solo la lista), los avisos, las sesiones, los dispositivos con notificaciones, las elecciones de cookies y lo suyo en el registro de actividad), la carpeta ficheros (foto y documentos de titulaciones y lesiones) y LEEME.txt, que lo explica. Una descarga cada 5 minutos y 5 al día por cuenta (409 privacy.export_too_soon con los minutos que faltan). Queda anotada en el registro de actividad. No se guarda en caché.")
            .Produces(StatusCodes.Status200OK, contentType: "application/zip")
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapPost("/deletion", async (RequestAccountDeletionCommand command, HttpContext http, IMyDataRepository myData, IPresenceRepository presence, CancellationToken ct) =>
            {
                var deletion = await myData.RequestDeletionAsync(command, ct);
                // La cuenta ya no se puede usar: fuera de la lista de gente en sesión y sin la cookie que la renovaba.
                await presence.EndAsync(ct);
                RefreshCookie.Clear(http);
                return deletion;
            })
            .WithName("RequestAccountDeletion")
            .WithSummary("Darme de baja")
            .WithDescription("Club, cuerpo técnico o jugador (el administrador, 403), con su contraseña (400 en password si no es; cinco fallos bloquean la cuenta 15 minutos, 409 auth.locked_out). Desde ese momento la cuenta no se puede usar: los tokens dejan de valer, se cierran todas sus sesiones y se borra la cookie. Se borra pasados 30 días (dueAt), salvo que se cancele antes con POST /api/auth/deletion/cancel; mientras, el login responde 409 privacy.deletion_pending con la fecha. La renovación de la licencia se cancela, sin devolución. Un club con saldo de pases sin cobrar o con un cobro de camino al banco no puede darse de baja hasta cobrarlo (409 privacy.deletion_balance o privacy.deletion_payout_open). 409 privacy.deletion_pending si ya la había pedido. Llega un correo con la fecha y queda anotada en el registro de actividad.")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapPost("/deletion/cancel", async (CancelAccountDeletionCommand command, HttpContext http, IMyDataRepository myData, CancellationToken ct) =>
                RefreshCookie.Issue(http, await myData.CancelDeletionAsync(command, ct)))
            .AllowAnonymous()
            .WithName("CancelAccountDeletion")
            .WithSummary("Cancelar la baja")
            .WithDescription("Sin sesión (con la baja pedida no se puede entrar), con el email y la contraseña, como en /login. La cuenta vuelve a estar como antes y entra con una sesión nueva: devuelve el JWT y la cuenta, y deja la cookie que renueva la sesión. La renovación de la licencia, cancelada al pedir la baja, no se reanuda sola. 401 si el email o la contraseña no son; 409 privacy.no_deletion_pending si la cuenta no tiene ninguna baja pendiente. Llega un correo de aviso y queda anotada en el registro de actividad.")
            .Produces<AuthResponse>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status409Conflict);

        return app;
    }
}
