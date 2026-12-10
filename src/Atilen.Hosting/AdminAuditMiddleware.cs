using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Audit;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Atilen.Hosting;

// Cada escritura de administración que sale bien (las rutas con la política de administrador, en la API y en el servicio
// de vídeo) queda en el registro de actividad con el resumen de su endpoint, sin tener que acordarse en cada caso de uso:
// así no se escapa ninguna, tampoco las nuevas. No guarda el cuerpo de la petición, solo el método, la ruta y la consulta.
internal sealed class AdminAuditMiddleware(RequestDelegate next, ILogger<AdminAuditMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        await next(context);
        if (!IsAdminWrite(context) || context.Response.StatusCode is < 200 or > 299) return;

        var endpoint = context.GetEndpoint()!;
        var summary = endpoint.Metadata.GetMetadata<IEndpointSummaryMetadata>()?.Summary ?? endpoint.DisplayName ?? "Cambio";
        var detail = $"{context.Request.Method} {context.Request.Path}{context.Request.QueryString}";
        try
        {
            var handler = context.RequestServices.GetRequiredService<ICommandHandler<RecordAdminChangeCommand, bool>>();
            // La respuesta ya ha salido: aunque el navegador se vaya, el cambio se anota.
            await handler.Handle(new RecordAdminChangeCommand(summary, detail), CancellationToken.None);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "No se pudo anotar en el registro de actividad el cambio del administrador {Detail}", detail);
        }
    }

    private static bool IsAdminWrite(HttpContext context) =>
        !HttpMethods.IsGet(context.Request.Method)
        && !HttpMethods.IsHead(context.Request.Method)
        && !HttpMethods.IsOptions(context.Request.Method)
        && context.GetEndpoint() is { } endpoint
        && endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>().Any(a => a.Policy == AuthClaims.AdminPolicy)
        && context.User.HasClaim(AuthClaims.Admin, "true");
}

public static class AdminAuditExtensions
{
    // Después de UseAuthorization: solo anota lo que el administrador ha podido hacer.
    public static IApplicationBuilder UseAdminAudit(this IApplicationBuilder app) => app.UseMiddleware<AdminAuditMiddleware>();
}
