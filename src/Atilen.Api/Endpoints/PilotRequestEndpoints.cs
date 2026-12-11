using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Pilot;
using Atilen.Domain.Pilot;
using Atilen.Hosting;
using Atilen.Repository.Pilot;

namespace Atilen.Api.Endpoints;

internal static class PilotRequestEndpoints
{
    public sealed record PilotRequestStatusBody(PilotRequestStatus Status);

    public sealed record PilotRequestInvitationBody(Guid TeamId, int? ExpiresInDays);

    public static IEndpointRouteBuilder MapPilotRequestEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/pilot-requests", async (SubmitPilotRequestCommand command, IPilotRequestsRepository pilot, CancellationToken ct) =>
            {
                await pilot.SubmitAsync(command, ct);
                return Results.Accepted();
            })
            .WithTags("Piloto")
            .AllowAnonymous()
            .RequireRateLimiting(PublicRateLimits.PilotRequest)
            .WithName("SubmitPilotRequest")
            .WithSummary("Pedir el piloto (formulario público)")
            .WithDescription("Sin sesión, mientras la beta está cerrada: un club pide probar Atilen con su nombre, quién escribe (nombre, cargo, correo y teléfono opcional), los equipos que lo usarían y un mensaje. Responde siempre 202: website es una trampa para robots (con algo, no se guarda) y si el mismo correo ya tiene una solicitud abierta del último mes tampoco se guarda otra. Lo guardado avisa por correo al administrador (Alerts:Email) y se borra al año de su último cambio. 3 por hora desde una misma dirección IP (429 y Retry-After después).")
            .Produces(StatusCodes.Status202Accepted)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        var admin = app.MapGroup("/api/admin/pilot-requests").WithTags("Admin").RequireAuthorization(AuthClaims.AdminPolicy);

        admin.MapGet("", (IPilotRequestsRepository pilot, CancellationToken ct) => pilot.ListAsync(ct))
            .WithName("GetPilotRequests")
            .WithSummary("Solicitudes de piloto")
            .WithDescription("Todas, de la más reciente a la más antigua, con su estado (New, Contacted, Invited, Discarded) y, si ya tiene invitación, su código. Solo administradores.");

        admin.MapPut("/{id:guid}/status", (Guid id, PilotRequestStatusBody body, IPilotRequestsRepository pilot, CancellationToken ct) => pilot.ChangeStatusAsync(id, body.Status, ct))
            .WithName("ChangePilotRequestStatus")
            .WithSummary("Cambiar el estado de una solicitud de piloto")
            .WithDescription("New, Contacted o Discarded. Una ya invitada no cambia (422); para invitar, POST .../invitation. Solo administradores.")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        admin.MapPost("/{id:guid}/invitation", (Guid id, PilotRequestInvitationBody body, IPilotRequestsRepository pilot, CancellationToken ct) =>
                pilot.InviteAsync(new InvitePilotRequestCommand(id, body.TeamId, body.ExpiresInDays), ct))
            .WithName("InvitePilotRequest")
            .WithSummary("Invitar al club de una solicitud de piloto")
            .WithDescription("Crea la invitación de siempre para el equipo elegido (teamId del buscador GET /api/admin/club-invitations/clubs), con el nombre del club de la solicitud como nota, y la deja invitada con ella; devuelve el código para copiar el enlace. 409 si ya tenía invitación o el club ya tiene cuenta. Solo administradores.")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        return app;
    }
}
