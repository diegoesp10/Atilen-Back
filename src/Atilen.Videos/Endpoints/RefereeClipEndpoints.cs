using Atilen.Repository.Referees;

namespace Atilen.Videos.Endpoints;

// Jugadas que un equipo adjunta a su nota a un árbitro para enseñar un acierto o un error. Son públicas, como la nota: se
// ven sin cuenta, desde el acta del partido y la ficha del árbitro. Viven aquí porque solo este servicio tiene el almacén.
internal static class RefereeClipEndpoints
{
    public static IEndpointRouteBuilder MapRefereeClipEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/media/referee-clips").WithTags("Árbitros").AllowAnonymous();

        group.MapGet("/{clipId:guid}/stream", async (Guid clipId, HttpContext http, IRefereeClipMediaRepository media, CancellationToken ct) =>
            {
                var stream = await media.OpenStreamAsync(clipId, ct);
                // El enlace firmado caduca: el reproductor vuelve a pedir esta dirección, nunca la guarda.
                http.Response.Headers.CacheControl = "no-store";
                if (stream.Redirect is { } link) return Results.Redirect(link.AbsoluteUri);
                return Results.File(stream.Content!, stream.ContentType, enableRangeProcessing: true);
            })
            .WithName("StreamRefereeClip")
            .WithSummary("Ver una jugada adjunta a una nota a un árbitro")
            .WithDescription("Pública, sin token: el id es el de la jugada adjunta (clips[].id de las notas en GET /api/matches/{matchId}/officials y GET /api/referees/{refereeId}). Responde 302 a un enlace firmado y corto de R2 del recorte. 404 si no existe o la administración la retiró; 409 referee.clip_not_ready mientras se prepara.")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapGet("/{clipId:guid}/poster", async (Guid clipId, HttpContext http, IRefereeClipMediaRepository media, CancellationToken ct) =>
            {
                var poster = await media.GetPosterAsync(clipId, ct);
                // Pública, pero corta: si la administración la retira, deja de verse en una hora como mucho.
                http.Response.Headers.CacheControl = "public, max-age=3600";
                return Results.File(poster.Content, "image/jpeg");
            })
            .WithName("GetRefereeClipPoster")
            .WithSummary("Portada de una jugada adjunta a una nota a un árbitro")
            .WithDescription("JPEG de 360 px de alto del fotograma central del recorte, cuando está listo (hasPoster). Pública, sin token; 404 si no existe o está retirada.")
            .Produces(StatusCodes.Status200OK, contentType: "image/jpeg")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        return app;
    }
}
