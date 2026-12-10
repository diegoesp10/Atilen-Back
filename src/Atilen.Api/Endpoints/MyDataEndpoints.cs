using Atilen.Repository.Privacy;

namespace Atilen.Api.Endpoints;

// Lo que cada cuenta puede hacer con sus propios datos (RGPD): descargarlos.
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

        return app;
    }
}
