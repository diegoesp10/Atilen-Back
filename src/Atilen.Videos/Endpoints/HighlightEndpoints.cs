using Atilen.Hosting;
using Atilen.Repository.Highlights;

namespace Atilen.Videos.Endpoints;

// Jugadas destacadas: recortes del vídeo de un partido que el cuerpo técnico y los jugadores de la plantilla guardan en su
// biblioteca. Viven en el servicio de vídeo porque los recorta él (con el mismo almacén y el mismo ffmpeg).
internal static class HighlightEndpoints
{
    public static IEndpointRouteBuilder MapHighlightEndpoints(this IEndpointRouteBuilder app)
    {
        MapFromVideo(app);
        MapLibrary(app);
        MapClub(app);
        return app;
    }

    // Las de los jugadores del club, para la cuenta del club: las ve aunque la licencia haya caducado, como su espacio.
    private static void MapClub(IEndpointRouteBuilder app)
    {
        app.MapGet("/media/clubs/me/highlights", (IHighlightsRepository highlights, CancellationToken ct) => highlights.GetClubAsync(ct))
            .WithTags("Jugadas destacadas")
            .RequireAuthorization()
            .WithName("GetClubHighlights")
            .WithSummary("Jugadas destacadas de los jugadores del club")
            .WithDescription("Solo la cuenta del club. Las jugadas que la licencia del club cubre a cada jugador a la vez (LicensingSettings.HighlightsPerPlayer) y, por equipo, cada jugador con cuenta en la app: cuántas le cubre ahora el club y sus jugadas de vídeos del club (también las que cubre su licencia). Aparte, quienes ya no están en el club y siguen teniendo jugadas de sus vídeos: pasaron a su cuenta al irse y ya no le cuentan. Las ve con POST /media/highlights/{id}/ticket y GET …/poster, como su dueño. Las del cuerpo técnico no salen aquí (sí, con lo que ocupan, en GET /media/clubs/me/storage).")
            .ProducesProblem(StatusCodes.Status403Forbidden);

        // Los recortes que ocupan el espacio de sus equipos (clips de GET /media/clubs/me/storage), sean de quien sean.
        var clips = app.MapGroup("/media/clubs/me/storage/clips/{clipId:guid}").WithTags("Espacio de vídeo");

        clips.MapPost("/ticket", (Guid clipId, IHighlightsRepository highlights, CancellationToken ct) => highlights.IssueClubClipTicketAsync(clipId, ct))
            .RequireAuthorization()
            .WithName("IssueClubClipTicket")
            .WithSummary("Ticket para ver un recorte de jugada del espacio del club")
            .WithDescription("Solo la cuenta del club y de un recorte de un vídeo de sus equipos (los de clips en GET /media/clubs/me/storage), lo guardara quien lo guardara: cuerpo técnico, jugador o nota a un árbitro. 404 si no es de sus equipos; 409 highlight.not_ready mientras se prepara. Para GET /media/clubs/me/storage/clips/{clipId}/stream?ticket=..., como el de los vídeos.")
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        clips.MapGet("/stream", async (Guid clipId, string ticket, HttpContext http, IHighlightsRepository highlights, CancellationToken ct) =>
            {
                var stream = await highlights.OpenClubClipStreamAsync(clipId, ticket, ct);
                http.Response.Headers.CacheControl = "no-store";
                if (stream.Redirect is { } link) return Results.Redirect(link.AbsoluteUri);
                return Results.File(stream.Content!, stream.ContentType, enableRangeProcessing: true);
            })
            .WithName("StreamClubClip")
            .WithSummary("Ver un recorte de jugada del espacio del club")
            .WithDescription("Con un ticket vigente de POST /media/clubs/me/storage/clips/{clipId}/ticket (el reproductor no puede mandar el token). Responde 302 a un enlace firmado y corto de R2 del recorte.")
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        clips.MapGet("/poster", async (Guid clipId, HttpContext http, IHighlightsRepository highlights, CancellationToken ct) =>
            {
                var poster = await highlights.GetClubClipPosterAsync(clipId, ct);
                // La portada de un recorte no cambia nunca: el navegador la guarda, solo para esta cuenta.
                http.Response.Headers.CacheControl = "private, max-age=86400";
                return Results.File(poster.Content, "image/jpeg");
            })
            .RequireAuthorization()
            .WithName("GetClubClipPoster")
            .WithSummary("Portada de un recorte de jugada del espacio del club")
            .WithDescription("JPEG de 360 px de alto del fotograma central del recorte. Solo la cuenta del club y de un recorte de sus equipos; 404 si no lo es o aún no tiene portada.")
            .Produces(StatusCodes.Status200OK, contentType: "image/jpeg")
            .ProducesProblem(StatusCodes.Status404NotFound);
    }

    // Guardar una jugada de un vídeo pasa por la puerta de licencias del equipo que lo subió, como verlo.
    private static void MapFromVideo(IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/media/videos/{videoId:guid}").WithTags("Jugadas destacadas").RequireAuthorization().RequireLicense(LicenseScope.Video);

        group.MapGet("/highlight-editor", (Guid videoId, IHighlightsRepository highlights, CancellationToken ct) => highlights.GetEditorAsync(videoId, ct))
            .WithName("GetHighlightEditor")
            .WithSummary("Lo que necesita el editor de jugadas de un vídeo")
            .WithDescription("Si la cuenta puede guardar jugadas de este vídeo (el cuerpo técnico vigente y los jugadores en activo de la plantilla que lo subió; nunca el club ni quien lo ve con un pase), la duración mínima y máxima de una jugada, su cupo (quota: cuántas tiene, las que le cubre el club del vídeo, si tiene su licencia y si puede guardar otra) y los protagonistas posibles: los jugadores en activo de la plantilla para el cuerpo técnico; para el jugador, solo él.")
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPost("/highlights", (Guid videoId, CreateHighlightRequest request, IHighlightsRepository highlights, CancellationToken ct) => highlights.CreateAsync(videoId, request, ct))
            .WithName("CreateHighlight")
            .WithSummary("Guardar una jugada del vídeo en la biblioteca propia")
            .WithDescription("Cuerpo técnico vigente o jugador en activo de la plantilla del vídeo. Un tramo de 3 a 60 s (segundos del archivo, a la décima, como los momentos del Ojeador), título, tipo y protagonistas (el jugador es siempre el protagonista de las suyas). Queda en cola para recortarse (status Pending → Rendering → Ready, en segundos): el recorte es un MP4 propio y sigue aunque se borre el vídeo; el mismo tramo guardado por varias cuentas es un solo recorte. La jugada la cubre el club del vídeo (al cuerpo técnico, siempre; al jugador, mientras no tenga todas las que le cubre a la vez, LicensingSettings.HighlightsPerPlayer) y entonces su recorte cuenta en el espacio de vídeo del club (409 video.club_storage_full si no cabe); si no, la cubre la licencia individual del jugador y no cuenta en el club. Con sendToPlayers, el cuerpo técnico se la manda también a los protagonistas que tienen cuenta y sitio (aviso HighlightReceived). 409 highlight.already_saved si ya tiene ese tramo; 409 highlight.club_quota_full si el jugador ya tiene todas las que le cubre el club y no tiene licencia propia; 409 highlight.limit_reached en el máximo por cuenta.")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);
    }

    private static void MapLibrary(IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/media/highlights").WithTags("Jugadas destacadas");

        group.MapGet("", (IHighlightsRepository highlights, CancellationToken ct) => highlights.ListMineAsync(ct))
            .RequireAuthorization()
            .WithName("ListMyHighlights")
            .WithSummary("Mis jugadas")
            .WithDescription("La biblioteca de jugadas de la cuenta (técnico o jugador), de la más nueva a la más antigua: título, tipo, origen (y quién la mandó), partido, tramo, estado del recorte, protagonistas y qué club la cubre (coveredBy). Se conservan aunque la cuenta deje el club o la plantilla y aunque se borre el vídeo del partido. Las ve su dueña y, las de un jugador, el club del vídeo.")
            .ProducesProblem(StatusCodes.Status403Forbidden);

        group.MapGet("/quota", (IHighlightsRepository highlights, CancellationToken ct) => highlights.GetMyQuotaAsync(ct))
            .RequireAuthorization()
            .WithName("GetMyHighlightQuota")
            .WithSummary("Cuántas jugadas puede tener la cuenta")
            .WithDescription("Cuántas tiene y el máximo por cuenta; al jugador, además, cuántas le cubre a la vez el club de su plantilla (si tiene licencia vigente), cuántas de las suyas cubre ahora y si tiene su licencia individual, con la que puede tener más.")
            .ProducesProblem(StatusCodes.Status403Forbidden);

        group.MapPut("/{highlightId:guid}", (Guid highlightId, UpdateHighlightRequest request, IHighlightsRepository highlights, CancellationToken ct) => highlights.UpdateAsync(highlightId, request, ct))
            .RequireAuthorization()
            .WithName("UpdateHighlight")
            .WithSummary("Cambiar título, tipo o protagonistas de una jugada propia")
            .WithDescription("Los protagonistas solo en las del cuerpo técnico: los que ya estaban se pueden dejar aunque hayan dejado la plantilla; los nuevos, jugadores en activo. El tramo no se cambia: para otro tramo, otra jugada.")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        group.MapDelete("/{highlightId:guid}", (Guid highlightId, IHighlightsRepository highlights, CancellationToken ct) => highlights.DeleteAsync(highlightId, ct))
            .RequireAuthorization()
            .WithName("DeleteHighlight")
            .WithSummary("Quitar una jugada de la biblioteca propia")
            .WithDescription("A quien se la mandaron no se le quita la suya. El recorte se borra (y deja de ocupar espacio) cuando ya no lo tiene ninguna cuenta.")
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapGet("/{highlightId:guid}/recipients", (Guid highlightId, IHighlightsRepository highlights, CancellationToken ct) => highlights.GetRecipientsAsync(highlightId, ct))
            .RequireAuthorization()
            .WithName("GetHighlightRecipients")
            .WithSummary("A quién se puede mandar una jugada")
            .WithDescription("Solo en las del cuerpo técnico vigente de la plantilla del vídeo: sus jugadores en activo, primero los protagonistas, con si tienen cuenta, si ya la tienen y si les queda sitio (hasRoom: el club les cubre alguna más o tienen su licencia).")
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPost("/{highlightId:guid}/send", (Guid highlightId, SendHighlightRequest request, IHighlightsRepository highlights, CancellationToken ct) => highlights.SendAsync(highlightId, request, ct))
            .RequireAuthorization()
            .WithName("SendHighlight")
            .WithSummary("Mandar una jugada a jugadores de la plantilla")
            .WithDescription("Solo el cuerpo técnico vigente. A cada jugador elegido con cuenta le llega su copia en «Mis jugadas» (el mismo recorte, sin ocupar más) y el aviso HighlightReceived; la cubre su club mientras le queden plazas y, si no, su licencia. Se salta a quien ya la tiene o no tiene sitio. 409 highlight.not_sendable si el recorte no se pudo preparar; 409 highlight.no_recipients si no le llega a nadie.")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapPost("/{highlightId:guid}/ticket", (Guid highlightId, IHighlightsRepository highlights, CancellationToken ct) => highlights.IssueTicketAsync(highlightId, ct))
            .RequireAuthorization()
            .WithName("IssueHighlightTicket")
            .WithSummary("Ticket de reproducción de una jugada")
            .WithDescription("La cuenta dueña o, en las de un jugador, la cuenta del club del vídeo; con el recorte listo (409 highlight.not_ready mientras se prepara). Para GET /media/highlights/{highlightId}/stream?ticket=..., como el de los vídeos.")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapGet("/{highlightId:guid}/stream", async (Guid highlightId, string ticket, HttpContext http, IHighlightsRepository highlights, CancellationToken ct) =>
            {
                var stream = await highlights.OpenStreamAsync(highlightId, ticket, ct);
                http.Response.Headers.CacheControl = "no-store";
                if (stream.Redirect is { } link) return Results.Redirect(link.AbsoluteUri);
                return Results.File(stream.Content!, stream.ContentType, enableRangeProcessing: true);
            })
            .WithName("StreamHighlight")
            .WithSummary("Reproducir una jugada")
            .WithDescription("Con un ticket vigente de POST /media/highlights/{highlightId}/ticket. Responde 302 a un enlace firmado de R2 del recorte.")
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapGet("/{highlightId:guid}/poster", async (Guid highlightId, HttpContext http, IHighlightsRepository highlights, CancellationToken ct) =>
            {
                var poster = await highlights.GetPosterAsync(highlightId, ct);
                // La portada de un recorte no cambia nunca: el navegador la guarda, solo para esta cuenta.
                http.Response.Headers.CacheControl = "private, max-age=86400";
                return Results.File(poster.Content, "image/jpeg");
            })
            .RequireAuthorization()
            .WithName("GetHighlightPoster")
            .WithSummary("Portada de una jugada")
            .WithDescription("JPEG de 360 px de alto del fotograma central del recorte, cuando está listo (hasPoster); la cuenta dueña o, en las de un jugador, la del club del vídeo.")
            .Produces(StatusCodes.Status200OK, contentType: "image/jpeg")
            .ProducesProblem(StatusCodes.Status404NotFound);
    }
}
