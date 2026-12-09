using Atilen.Repository.Videos;

namespace Atilen.Api.Endpoints;

// Rutas del grupo /api/squads de SquadEndpoints, que pone la autenticación y la puerta de licencias del equipo.
internal static class SquadVideoAnalysisEndpoints
{
    public static RouteGroupBuilder MapSquadVideoAnalysisEndpoints(this RouteGroupBuilder group)
    {
        group.MapGet("/{squadId:guid}/matches/{matchId:guid}/video-analysis", (Guid squadId, Guid matchId, IVideoAnalysisRepository analysis, CancellationToken ct) => analysis.GetAsync(squadId, matchId, ct))
            .WithName("GetMatchVideoAnalysis")
            .WithSummary("Propuesta de acta interna que sale del vídeo")
            .WithDescription("Club propietario, cuerpo técnico vigente y el administrador (solo lectura). Un elemento por vídeo de la plantilla en el partido con el estado de su análisis (NotRequested, WaitingForVideo, Pending, Running con su %, Ready, Failed con el motivo o Cancelled), la calidad (fotogramas con balón y con el campo calibrado), los datos de los dos equipos que ha separado el analizador (él no sabe cuál es el del club) y los jugadores seguidos con la URL de su recorte y lo que propone para su línea. El análisis lo hace el analizador que esté en marcha al terminar la compresión; analyzerOnline dice si hay alguno encendido (si no, lo que está en cola no avanza).")
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapGet("/{squadId:guid}/matches/{matchId:guid}/video-analysis/stamp", (Guid squadId, Guid matchId, IVideoAnalysisRepository analysis, CancellationToken ct) => analysis.GetStampAsync(squadId, matchId, ct))
            .WithName("GetMatchVideoAnalysisStamp")
            .WithSummary("Huella del análisis del vídeo, para seguirlo en directo")
            .WithDescription("Muy ligera (sin la propuesta, el acta oficial ni los recortes): cambia en cuanto cambia algo de lo que enseña el análisis (estado y avance, también de la compresión del vídeo, lo que cuenta en directo, el registro, las pausas, lo volcado, si hay analizador). Si no coincide con el stamp del análisis que se tiene, se vuelve a pedir entero. Mismos permisos que el análisis.")
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPost("/{squadId:guid}/matches/{matchId:guid}/video-analysis", (Guid squadId, Guid matchId, RequestVideoAnalysisRequest? request, IVideoAnalysisRepository analysis, CancellationToken ct) => analysis.RequestAsync(squadId, matchId, request, ct))
            .WithName("RequestMatchVideoAnalysis")
            .WithSummary("Analizar (o volver a analizar) el vídeo del partido")
            .WithDescription("Club propietario o cuerpo técnico vigente. Pone en la cola de análisis el vídeo indicado (o todos los de la plantilla en el partido) y olvida la propuesta anterior. La cola la atiende el analizador que esté en marcha (el del servicio de vídeo, o uno aparte con GPU con Start-Analyzer.ps1): tarda unos dos tercios de lo que dura el vídeo. 409 si no se admiten análisis en este servidor (Analysis:Enabled), si el vídeo todavía se está comprimiendo o si ya está en cola o analizándose. El cuerpo es opcional.")
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        group.MapPost("/{squadId:guid}/matches/{matchId:guid}/video-analysis/cancel", (Guid squadId, Guid matchId, CancelVideoAnalysisRequest? request, IVideoAnalysisRepository analysis, CancellationToken ct) => analysis.CancelAsync(squadId, matchId, request, ct))
            .WithName("CancelMatchVideoAnalysis")
            .WithSummary("Cancelar el análisis del vídeo del partido")
            .WithDescription("Club propietario o cuerpo técnico vigente. Para lo que está en cola o analizándose del vídeo indicado (o de todos los de la plantilla en el partido): queda como Cancelled y se puede volver a pedir. También lo que está en pausa. El analizador lo nota en unos segundos, para el proceso de Python y no guarda nada. 409 (video_analysis.not_active) si no hay nada en cola, analizándose ni en pausa. El cuerpo es opcional.")
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapPost("/{squadId:guid}/matches/{matchId:guid}/video-analysis/pause", (Guid squadId, Guid matchId, CancelVideoAnalysisRequest? request, IVideoAnalysisRepository analysis, CancellationToken ct) => analysis.PauseAsync(squadId, matchId, request, true, ct))
            .WithName("PauseMatchVideoAnalysis")
            .WithSummary("Pausar el análisis del vídeo del partido")
            .WithDescription("Club propietario o cuerpo técnico vigente. Lo que está en cola no se empieza y lo que se está analizando espera donde va, sin perder nada (el analizador lo nota en unos segundos y para en el siguiente fotograma; la GPU deja de trabajar, pero la cola espera detrás). Queda como Paused. 422 (video_analysis.not_pausable) si no hay nada en cola ni analizándose. El cuerpo es opcional.")
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        group.MapPost("/{squadId:guid}/matches/{matchId:guid}/video-analysis/resume", (Guid squadId, Guid matchId, CancelVideoAnalysisRequest? request, IVideoAnalysisRepository analysis, CancellationToken ct) => analysis.PauseAsync(squadId, matchId, request, false, ct))
            .WithName("ResumeMatchVideoAnalysis")
            .WithSummary("Reanudar el análisis del vídeo del partido")
            .WithDescription("Club propietario o cuerpo técnico vigente. Sigue donde se quedó: lo que se estaba analizando continúa desde el mismo fotograma y lo que se pausó en cola vuelve a la cola. 422 (video_analysis.not_paused) si no hay nada en pausa. El cuerpo es opcional.")
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        group.MapPost("/{squadId:guid}/matches/{matchId:guid}/video-analysis/apply", (Guid squadId, Guid matchId, ApplyVideoAnalysisRequest request, IVideoAnalysisRepository analysis, CancellationToken ct) => analysis.ApplyAsync(squadId, matchId, request, ct))
            .WithName("ApplyMatchVideoAnalysis")
            .WithSummary("Volcar al acta interna lo aceptado de la propuesta del vídeo")
            .WithDescription("Club propietario o cuerpo técnico vigente, y solo en partidos disputados. Escribe por el mismo camino que PUT …/sheet y PUT …/team-stats, en nombre de quien lo vuelca: los datos de equipo marcados en teamFields (el valor del equipo y el del rival) y, por cada jugador seguido asignado a una ficha, sus tiros, tiros a puerta, paradas, recuperaciones, pérdidas y pases (sumando los tramos de un mismo jugador y las dos partes del partido). Un cero de la propuesta nunca borra lo apuntado y los goles solo se apuntan a quien no tenga ninguno. Si cambiaría un valor que ya está en el acta responde 409 (video_analysis.overwrite) con la lista de cambios, y hay que repetir la llamada con overwrite = true. Una línea nueva se crea con los minutos que se ha visto al jugador en el vídeo. Devuelve el acta y la propuesta ya actualizadas.")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        group.MapGet("/{squadId:guid}/matches/{matchId:guid}/video-analysis/crops/{tracklet:int}", async (Guid squadId, Guid matchId, int tracklet, Guid? videoId, HttpContext http, IVideoAnalysisRepository analysis, CancellationToken ct) =>
            {
                var crop = await analysis.GetCropAsync(squadId, matchId, tracklet, videoId, ct);
                http.Response.Headers.CacheControl = "private, max-age=86400";
                return Results.File(crop.Content, crop.ContentType);
            })
            .WithName("GetMatchVideoAnalysisCrop")
            .WithSummary("Recorte de un jugador seguido en el vídeo")
            .WithDescription("Club propietario, cuerpo técnico vigente y el administrador. JPEG con el mejor recorte del jugador seguido, para reconocerlo y asignarlo a una ficha. videoId indica el vídeo cuando el partido tiene dos partes.")
            .Produces(StatusCodes.Status200OK, contentType: "image/jpeg")
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        return group;
    }
}
