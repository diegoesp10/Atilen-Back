using Atilen.Application.Clubs.ManageTeams;
using Atilen.Application.Coaches.Qualifications;
using Atilen.Repository.Coaches;
using Microsoft.Net.Http.Headers;

namespace Atilen.Api.Endpoints;

// Titulaciones del cuerpo técnico: las escribe cada técnico en su perfil (/api/coaches/me) y salen en GetCoachProfile; el
// documento se abre por su propia ruta, con la sesión y el permiso comprobados en cada descarga.
internal static class CoachQualificationEndpoints
{
    public static IEndpointRouteBuilder MapCoachQualificationEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/coaches/{coachId:guid}/qualifications/{qualificationId:guid}/document", async (
                Guid coachId, Guid qualificationId, HttpContext context, ICoachesRepository coaches, CancellationToken ct) =>
            {
                var document = await coaches.OpenQualificationDocumentAsync(coachId, qualificationId, ct);
                context.Response.Headers.CacheControl = "private, no-store";
                context.Response.Headers.ContentDisposition = new ContentDispositionHeaderValue("inline") { FileNameStar = document.FileName }.ToString();
                return Results.Stream(document.Content, document.ContentType);
            })
            .RequireAuthorization()
            .WithTags("Cuerpo técnico")
            .WithName("GetQualificationDocument")
            .WithSummary("Abrir el documento de una titulación")
            .WithDescription("Su dueño siempre; cualquier otra cuenta con sesión, solo si la titulación es pública y él enseña el documento. Si no, 404 qualification.document_not_found, también cuando no existe: no da pistas de lo privado. No se guarda en caché.")
            .Produces(StatusCodes.Status200OK, contentType: "application/pdf")
            .ProducesProblem(StatusCodes.Status404NotFound);

        var group = app.MapGroup("/api/coaches/me/qualifications").WithTags("Cuerpo técnico").RequireAuthorization();

        group.MapPost("/", (QualificationRequest request, ICoachesRepository coaches, CancellationToken ct) => coaches.AddQualificationAsync(request, ct))
            .WithName("AddMyQualification")
            .WithSummary("Añadir una titulación a mi perfil")
            .WithDescription("Solo cuentas de técnico (entrenador, ayudante, fisio, delegado... también sin club). Como mucho 30. De entrada solo la ve él (isPublic = false); pública, sale en su perfil para cualquier cuenta con sesión, y el documento solo si además showsDocument. Devuelve todas las suyas en el orden del perfil.")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        group.MapPut("/{qualificationId:guid}", (Guid qualificationId, QualificationRequest request, ICoachesRepository coaches, CancellationToken ct) =>
                coaches.UpdateQualificationAsync(qualificationId, request, ct))
            .WithName("UpdateMyQualification")
            .WithSummary("Cambiar una titulación mía")
            .WithDescription("Lo escrito y quién la ve; el documento, si lo tiene, se queda. Devuelve todas las suyas.")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        group.MapDelete("/{qualificationId:guid}", (Guid qualificationId, ICoachesRepository coaches, CancellationToken ct) =>
                coaches.DeleteQualificationAsync(qualificationId, ct))
            .WithName("DeleteMyQualification")
            .WithSummary("Borrar una titulación mía")
            .WithDescription("Borra también su documento. Devuelve las que le quedan.")
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPut("/{qualificationId:guid}/document", async (Guid qualificationId, IFormFile file, ICoachesRepository coaches, CancellationToken ct) =>
            {
                await using var content = file.OpenReadStream();
                return await coaches.UploadQualificationDocumentAsync(qualificationId, new CrestUpload(file.FileName, file.ContentType, file.Length, content), ct);
            })
            .DisableAntiforgery()
            .WithName("UploadMyQualificationDocument")
            .WithSummary("Subir el documento de una titulación mía")
            .WithDescription("multipart/form-data con el campo file: el título escaneado, una foto o el certificado (PDF, JPG, PNG o WebP, hasta 10 MB). Uno por titulación: sustituye al anterior. Devuelve todas las suyas.")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        group.MapDelete("/{qualificationId:guid}/document", (Guid qualificationId, ICoachesRepository coaches, CancellationToken ct) =>
                coaches.DeleteQualificationDocumentAsync(qualificationId, ct))
            .WithName("DeleteMyQualificationDocument")
            .WithSummary("Quitar el documento de una titulación mía")
            .WithDescription("Borra el fichero; la titulación se queda. Devuelve todas las suyas.")
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        return app;
    }
}
