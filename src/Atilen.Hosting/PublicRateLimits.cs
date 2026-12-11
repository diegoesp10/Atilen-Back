using System.Globalization;
using System.Threading.RateLimiting;
using Atilen.Application.Abstractions.Errors;
using Atilen.Domain.Common.Errors;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Net.Http.Headers;

namespace Atilen.Hosting;

// Lo que puede pedir cada dirección IP en los formularios públicos, aparte del límite general (Throttling): para
// recuperar la contraseña, 5 enlaces cada 15 minutos y 20 comprobaciones del enlace o intentos de poner la contraseña
// (lo que llega a una misma cuenta lo limita aparte PasswordResetLimiter); para entrar con huella o cara, 60 pasos cada 15
// minutos (cada visita a «Entrar» pide un reto, y entrar, otro paso); para pedir el piloto, 3 solicitudes por hora.
// Detrás del proxy la IP es la del visitante (UseForwardedHeaders).
public static class PublicRateLimits
{
    public const string Forgot = "password-forgot";
    public const string Reset = "password-reset";
    public const string Passkey = "passkey-sign-in";
    public const string PilotRequest = "pilot-request";

    private sealed record Rule(int Permits, TimeSpan Window, string TooMany);

    private static readonly Dictionary<string, Rule> Rules = new()
    {
        [Forgot] = new(5, TimeSpan.FromMinutes(15), ErrorCode.AuthResetTooMany),
        [Reset] = new(20, TimeSpan.FromMinutes(15), ErrorCode.AuthResetTooMany),
        [Passkey] = new(60, TimeSpan.FromMinutes(15), ErrorCode.AuthPasskeyTooMany),
        [PilotRequest] = new(3, TimeSpan.FromHours(1), ErrorCode.PilotRequestTooMany),
    };

    public static IServiceCollection AddPublicRateLimits(this IServiceCollection services) =>
        services.AddRateLimiter(options =>
        {
            foreach (var (policy, rule) in Rules) options.AddPolicy(policy, http => PerIp(http, rule));
            options.OnRejected = RejectAsync;
        });

    private static RateLimitPartition<string> PerIp(HttpContext http, Rule rule) =>
        RateLimitPartition.GetFixedWindowLimiter(http.Connection.RemoteIpAddress?.ToString() ?? "desconocida", _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = rule.Permits,
            Window = rule.Window,
            QueueLimit = 0,
            AutoReplenishment = true,
        });

    private static async ValueTask RejectAsync(OnRejectedContext context, CancellationToken cancellationToken)
    {
        var http = context.HttpContext;
        var policy = http.GetEndpoint()?.Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName;
        var rule = policy is not null && Rules.TryGetValue(policy, out var found) ? found : Rules[Forgot];
        var retryAfter = context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var wait) ? wait : rule.Window;
        var minutes = Math.Max(1, (int)Math.Ceiling(retryAfter.TotalMinutes));

        http.Response.StatusCode = StatusCodes.Status429TooManyRequests;
        http.Response.Headers[HeaderNames.RetryAfter] = Math.Max(1, (int)Math.Ceiling(retryAfter.TotalSeconds)).ToString(CultureInfo.InvariantCulture);

        var language = GlobalExceptionHandler.Language(http.Request);
        var messages = http.RequestServices.GetRequiredService<IErrorMessageResolver>();
        var problem = new ProblemDetails
        {
            Status = StatusCodes.Status429TooManyRequests,
            Title = await messages.ResolveAsync(ErrorCode.TitleTooManyRequests, language, [], cancellationToken),
            Detail = await messages.ResolveAsync(rule.TooMany, language, [minutes], cancellationToken),
        };
        problem.Extensions["code"] = rule.TooMany;

        await http.RequestServices.GetRequiredService<IProblemDetailsService>()
            .WriteAsync(new ProblemDetailsContext { HttpContext = http, ProblemDetails = problem });
    }
}
