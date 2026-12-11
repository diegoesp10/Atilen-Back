using Atilen.Application.Auth;
using Atilen.Application.Auth.Passkeys;
using Atilen.Hosting;
using Atilen.Repository.Auth;

namespace Atilen.Api.Endpoints;

// Entrar con huella, cara o el PIN del dispositivo (passkeys de WebAuthn). Opcional: la contraseña sigue valiendo siempre.
// Va bajo /api/auth para que la cookie que renueva la sesión (limitada a esa ruta) llegue y se pueda poner al entrar.
internal static class PasskeyEndpoints
{
    public static IEndpointRouteBuilder MapPasskeyEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/auth/passkeys").WithTags("Auth");

        group.MapPost("/sign-in/options", (IPasskeysRepository passkeys, CancellationToken ct) => passkeys.BeginSignInAsync(ct))
            .AllowAnonymous()
            .RequireRateLimiting(PublicRateLimits.Passkey)
            .WithName("BeginPasskeySignIn")
            .WithSummary("Empezar a entrar con huella o cara")
            .WithDescription("Sin sesión ni email. Devuelve el reto (challengeId, 5 minutos y un solo uso) y las opciones para navigator.credentials.get(), sin lista de credenciales: el navegador ofrece las passkeys que tenga para esta web (también en el autocompletado del email). 60 pasos cada 15 minutos por dirección IP, contando también los de POST /sign-in.")
            .Produces<PasskeyOptionsDto>()
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        group.MapPost("/sign-in", async (CompletePasskeySignInCommand command, HttpContext http, IPasskeysRepository passkeys, CancellationToken ct) =>
                RefreshCookie.Issue(http, await passkeys.SignInAsync(command, ct)))
            .AllowAnonymous()
            .RequireRateLimiting(PublicRateLimits.Passkey)
            .WithName("PasskeySignIn")
            .WithSummary("Entrar con huella o cara")
            .WithDescription("Con lo que devuelve navigator.credentials.get() sobre el reto: si la firma del dispositivo vale, la misma respuesta que POST /api/auth/login (JWT de acceso y la cookie que renueva la sesión, según rememberMe). El dispositivo tiene que haber verificado a la persona (huella, cara o PIN). 401 auth.passkey_invalid si la passkey no es de ninguna cuenta que pueda entrar así o la firma no cuadra; 401 auth.locked_out con la cuenta bloqueada por intentos fallidos de contraseña; 409 auth.passkey_expired si el reto ha caducado o ya se usó; 409 privacy.deletion_pending con la baja pedida (se cancela con el email y la contraseña).")
            .Produces<AuthResponse>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        group.MapGet("/", (IPasskeysRepository passkeys, CancellationToken ct) => passkeys.ListAsync(ct))
            .RequireAuthorization()
            .WithName("ListPasskeys")
            .WithSummary("Dispositivos para entrar con huella o cara")
            .WithDescription("Club, cuerpo técnico o jugador: sus passkeys, de la más reciente a la más antigua, con su nombre, cuándo se dieron de alta y si están sincronizadas en su nube (sirven también en sus otros dispositivos). Nada biométrico: eso no sale nunca del dispositivo. El administrador no tiene (403).")
            .Produces<IReadOnlyList<PasskeyDto>>()
            .ProducesProblem(StatusCodes.Status403Forbidden);

        group.MapPost("/registration/options", (BeginPasskeyRegistrationCommand command, IPasskeysRepository passkeys, CancellationToken ct) =>
                passkeys.BeginRegistrationAsync(command, ct))
            .RequireAuthorization()
            .WithName("BeginPasskeyRegistration")
            .WithSummary("Empezar a dar de alta este dispositivo")
            .WithDescription("Con la contraseña de la cuenta (quien tenga la passkey entrará sin ella). Devuelve el reto (5 minutos, un solo uso y solo para esta cuenta) y las opciones para navigator.credentials.create(): passkey guardada en el dispositivo y con verificación de la persona; las que ya tiene la cuenta van excluidas, para no repetir dispositivo. Los fallos de contraseña cuentan para el bloqueo, como al cambiarla (409 auth.locked_out). Como mucho 10 por cuenta (409 auth.passkey_limit).")
            .Produces<PasskeyOptionsDto>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapPost("/", (CompletePasskeyRegistrationCommand command, IPasskeysRepository passkeys, CancellationToken ct) =>
                passkeys.RegisterAsync(command, ct))
            .RequireAuthorization()
            .WithName("RegisterPasskey")
            .WithSummary("Terminar el alta de este dispositivo")
            .WithDescription("Con lo que devuelve navigator.credentials.create() sobre el reto y un nombre para reconocerlo. Se guarda su clave pública (nunca la huella ni la cara) y al correo de la cuenta llega el aviso, por si no lo ha hecho su dueño. 409 auth.passkey_expired si el reto ha caducado, ya se usó o es de otra cuenta; 409 auth.passkey_rejected si la respuesta no se puede comprobar (otra web, sin verificar a la persona o un dispositivo ya dado de alta).")
            .Produces<PasskeyDto>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapPut("/{id}/name", (string id, PasskeyNameRequest request, IPasskeysRepository passkeys, CancellationToken ct) =>
                passkeys.RenameAsync(id, request, ct))
            .RequireAuthorization()
            .WithName("RenamePasskey")
            .WithSummary("Cambiar el nombre de un dispositivo")
            .WithDescription("id: el de la lista (base64url). 404 si la cuenta no tiene esa passkey.")
            .Produces<PasskeyDto>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapDelete("/{id}", async (string id, IPasskeysRepository passkeys, CancellationToken ct) =>
            {
                await passkeys.DeleteAsync(id, ct);
                return Results.NoContent();
            })
            .RequireAuthorization()
            .WithName("DeletePasskey")
            .WithSummary("Quitar un dispositivo")
            .WithDescription("Ese dispositivo deja de entrar con huella o cara; con la contraseña sigue pudiendo. Las sesiones que ya tenga abiertas siguen: para cerrarlas todas, cambiar la contraseña. 404 si la cuenta no tiene esa passkey.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound);

        return app;
    }
}
