using Atilen.Application.Clubs.ManageTeams;
using Atilen.Domain.Squads;
using Atilen.Repository.Squads;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;

namespace Atilen.Api.Endpoints;

// Rutas del grupo /api/squads de SquadEndpoints, que pone la autenticación y la puerta de licencias del equipo.
internal static class SquadInjuryEndpoints
{
    public static RouteGroupBuilder MapSquadInjuryEndpoints(this RouteGroupBuilder group)
    {
        group.MapGet("/injury-types", (ISquadsRepository squads, CancellationToken ct) => squads.ListInjuryTypesAsync(ct))
            .WithName("ListInjuryTypes")
            .WithSummary("Tipos de lesión con su duración media orientativa")
            .WithDescription("El catálogo que mantiene el administrador. Los retirados (active = false) salen marcados: no se ofrecen para lesiones nuevas, pero sí para corregir las que ya los tienen. El frontal propone la vuelta prevista sumando averageDays a la fecha de inicio. Cada uno dice lo que se pregunta de la lesión: un sitio fijo (baseSite, el tobillo en el esguince de tobillo) con lo que lo precisa si se sabe (sites), o una clase de sitio (siteKind: qué músculo, qué hueso...) con todos los de esa clase o solo los de sites; y si lleva grado (graded).");

        group.MapGet("/body-sites", (ISquadsRepository squads, CancellationToken ct) => squads.ListBodySitesAsync(ct))
            .WithName("ListBodySites")
            .WithSummary("Catálogo de sitios del cuerpo para las lesiones")
            .WithDescription("Músculos (con su grupo: el bíceps femoral en los isquiotibiales), huesos, tendones, ligamentos, articulaciones, cartílagos y zonas, de la cabeza a los pies, con si tienen lado (paired) y cómo concuerda el lado con su nombre (agreement). Salen también los retirados (active = false): no se ofrecen para lesiones nuevas, pero las que ya los tienen los enseñan.");

        group.MapGet("/{squadId:guid}/injuries", (Guid squadId, ISquadsRepository squads, CancellationToken ct) => squads.ListInjuriesAsync(squadId, ct))
            .WithName("ListSquadInjuries")
            .WithSummary("Lesiones de la plantilla (abiertas primero)")
            .WithDescription("Cuerpo técnico y jugadores vinculados; nadie de fuera las ve, ni con un pase.")
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPost("/{squadId:guid}/injuries", (Guid squadId, InjuryRequest request, ISquadsRepository squads, CancellationToken ct) => squads.RecordInjuryAsync(squadId, request, ct))
            .WithName("RecordInjury")
            .WithSummary("Poner a un jugador en estado de lesionado")
            .WithDescription("Solo cuerpo técnico. Un jugador solo puede tener una lesión abierta. Si no se indica la vuelta prevista se calcula con la duración media del tipo. Con matchId o trainingSessionId queda dicho dónde se lesionó (el parte, de ese día o de después); si es un partido, la posible lesión de su crónica para ese jugador queda registrada con ella. Devuelve todas las lesiones de la plantilla.")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapPut("/{squadId:guid}/injuries/{injuryId:guid}", (Guid squadId, Guid injuryId, InjuryRequest request, ISquadsRepository squads, CancellationToken ct) => squads.UpdateInjuryAsync(squadId, injuryId, request, ct))
            .WithName("UpdateInjury")
            .WithSummary("Corregir una lesión")
            .WithDescription("También dónde se lesionó (matchId, trainingSessionId o ninguno): enlazarla a un partido registra la posible lesión de su crónica para ese jugador, y llevarla a otro sitio descarta la que se registró con ella.")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPost("/{squadId:guid}/injuries/{injuryId:guid}/close", (Guid squadId, Guid injuryId, CloseInjuryRequest request, ISquadsRepository squads, CancellationToken ct) => squads.CloseInjuryAsync(squadId, injuryId, request, ct))
            .WithName("CloseInjury")
            .WithSummary("Dar el alta")
            .WithDescription("Con el día del alta real (por defecto hoy; nunca posterior a hoy ni anterior al parte): de ahí salen los días que tardó en recuperarse.")
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        group.MapPost("/{squadId:guid}/injuries/{injuryId:guid}/reopen", (Guid squadId, Guid injuryId, ISquadsRepository squads, CancellationToken ct) => squads.ReopenInjuryAsync(squadId, injuryId, ct))
            .WithName("ReopenInjury")
            .WithSummary("Deshacer un alta dada por error")
            .WithDescription("La lesión vuelve a estar abierta como si no se hubiera dado el alta. Si la lesión ha vuelto después de un alta de verdad, se registra una recaída (POST …/relapse), que no borra esa alta. 409 injury.has_relapse si ya tiene una recaída detrás.")
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapPost("/{squadId:guid}/injuries/{injuryId:guid}/relapse", (Guid squadId, Guid injuryId, RelapseRequest request, ISquadsRepository squads, CancellationToken ct) => squads.RecordRelapseAsync(squadId, injuryId, request, ct))
            .WithName("RecordInjuryRelapse")
            .WithSummary("Registrar una recaída de una lesión superada")
            .WithDescription("Solo cuerpo técnico. Crea una lesión nueva del mismo tipo enlazada a la superada, que conserva su alta y sus días de baja. Devuelve todas las lesiones de la plantilla.")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        group.MapGet("/{squadId:guid}/players/{squadPlayerId:guid}/injuries", (Guid squadId, Guid squadPlayerId, ISquadsRepository squads, CancellationToken ct) => squads.GetPlayerInjuryHistoryAsync(squadId, squadPlayerId, ct))
            .WithName("GetPlayerInjuryHistory")
            .WithSummary("Historial de lesiones de un jugador en el club")
            .WithDescription("Las de esta temporada y las de la misma persona en las plantillas de otras temporadas y equipos del club, con los días del parte al alta. El club, el cuerpo técnico y el propio jugador (403 injury.private para sus compañeros); el administrador, para leer.")
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapDelete("/{squadId:guid}/injuries/{injuryId:guid}", (Guid squadId, Guid injuryId, ISquadsRepository squads, CancellationToken ct) => squads.DeleteInjuryAsync(squadId, injuryId, ct))
            .WithName("DeleteInjury")
            .WithSummary("Borrar una lesión registrada por error")
            .WithDescription("Solo cuerpo técnico. Se borran también sus pruebas e informes.")
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapGet("/{squadId:guid}/injury-proposals", (Guid squadId, ISquadsRepository squads, CancellationToken ct) => squads.ListInjuryProposalsAsync(squadId, ct))
            .WithName("ListInjuryProposals")
            .WithSummary("Posibles lesiones sacadas de las crónicas de los partidos")
            .WithDescription("Club, cuerpo técnico y administrador (solo para leer). Las que nadie ha registrado ni descartado, con la frase de la crónica, el minuto en que el jugador dejó el campo según el acta oficial y el tipo de lesión que encaja. Ninguna es una lesión hasta que se registra con POST /injuries y su proposalId.")
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPost("/{squadId:guid}/injury-proposals/{proposalId:guid}/dismiss", (Guid squadId, Guid proposalId, ISquadsRepository squads, CancellationToken ct) => squads.DismissInjuryProposalAsync(squadId, proposalId, ct))
            .WithName("DismissInjuryProposal")
            .WithSummary("Descartar una posible lesión")
            .WithDescription("Club o cuerpo técnico. No se registra nada y su aviso queda resuelto. Devuelve las posibles lesiones que quedan.")
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapGet("/{squadId:guid}/matches/{matchId:guid}/injuries", (Guid squadId, Guid matchId, ISquadsRepository squads, CancellationToken ct) => squads.ListMatchInjuriesAsync(squadId, matchId, ct))
            .WithName("ListMatchInjuries")
            .WithSummary("Lesiones de la plantilla en un partido")
            .WithDescription("Para los sucesos del partido. Las que se hicieron en él (confirmed), para quien ve las lesiones de la plantilla (un jugador, solo las suyas), y las posibles de la crónica de quien no tiene ya una de ese partido, solo para el club, el cuerpo técnico y el administrador.")
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapGet("/{squadId:guid}/injury-occasions", (Guid squadId, ISquadsRepository squads, CancellationToken ct) => squads.ListInjuryOccasionsAsync(squadId, ct))
            .WithName("ListInjuryOccasions")
            .WithSummary("Partidos y entrenamientos en que se pudo lesionar un jugador")
            .WithDescription("Para el «¿Dónde se lesionó?» del formulario de lesión: los partidos de liga del equipo en esta temporada y los entrenamientos de la plantilla que ya han empezado, los más recientes primero. Club, cuerpo técnico y administrador (solo para leer).")
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPost("/{squadId:guid}/injuries/{injuryId:guid}/documents", async (
                Guid squadId, Guid injuryId, IFormFile file, [FromForm] InjuryDocumentKind kind, [FromForm] string? note,
                ISquadsRepository squads, CancellationToken ct) =>
            {
                await using var content = file.OpenReadStream();
                return await squads.UploadInjuryDocumentAsync(squadId, injuryId, kind, note, new CrestUpload(file.FileName, file.ContentType, file.Length, content), ct);
            })
            .DisableAntiforgery()
            .WithName("UploadInjuryDocument")
            .WithSummary("Adjuntar una prueba o un informe a una lesión")
            .WithDescription("Club o cuerpo técnico vigente. multipart/form-data con file (PDF, JPG, PNG o WebP, hasta 15 MB), kind (Imaging, MedicalReport u Other) y note opcional (hasta 200 caracteres). Como mucho 10 por lesión. Devuelve todas las lesiones de la plantilla.")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        group.MapGet("/{squadId:guid}/injuries/{injuryId:guid}/documents/{documentId:guid}", async (
                Guid squadId, Guid injuryId, Guid documentId, HttpContext context, ISquadsRepository squads, CancellationToken ct) =>
            {
                var document = await squads.OpenInjuryDocumentAsync(squadId, injuryId, documentId, ct);
                context.Response.Headers.CacheControl = "private, no-store";
                context.Response.Headers.ContentDisposition = new ContentDispositionHeaderValue("inline") { FileNameStar = document.FileName }.ToString();
                return Results.Stream(document.Content, document.ContentType);
            })
            .WithName("GetInjuryDocument")
            .WithSummary("Abrir una prueba o un informe de una lesión")
            .WithDescription("El club, el cuerpo técnico vigente y el propio jugador; nadie más, tampoco el administrador (403 injury_document.private). No se guarda en caché.")
            .Produces(StatusCodes.Status200OK, contentType: "application/pdf")
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapDelete("/{squadId:guid}/injuries/{injuryId:guid}/documents/{documentId:guid}", (Guid squadId, Guid injuryId, Guid documentId, ISquadsRepository squads, CancellationToken ct) =>
                squads.DeleteInjuryDocumentAsync(squadId, injuryId, documentId, ct))
            .WithName("DeleteInjuryDocument")
            .WithSummary("Quitar una prueba o un informe de una lesión")
            .WithDescription("Club o cuerpo técnico vigente. Borra también el fichero. Devuelve todas las lesiones de la plantilla.")
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        return group;
    }
}
