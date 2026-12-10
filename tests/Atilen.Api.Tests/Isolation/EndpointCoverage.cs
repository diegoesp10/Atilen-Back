using System.Text.RegularExpressions;
using Atilen.Api.Tests.Support;
using Atilen.Application.Abstractions.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Atilen.Api.Tests.Isolation;

public sealed record ApiEndpoint(string? Name, string Method, string Route, bool AdminOnly);

// Los endpoints de la API tal como los atiende (EndpointDataSource): los de administración se reconocen por su política y
// se prueban solos; cada uno de los demás o está en OpenEndpoints (con el porqué) o tiene su prueba de aislamiento.
internal static partial class EndpointCoverage
{
    // MapHealthChecks: el estado del proceso, sin datos de nadie (lo mira Docker).
    private const string HealthRoute = "/api/health";

    public static List<ApiEndpoint> Endpoints(ApiHost host) =>
        [.. host.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .Where(e => e.RoutePattern.RawText?.StartsWith("/api/", StringComparison.Ordinal) == true && e.RoutePattern.RawText != HealthRoute)
            .SelectMany(e => (e.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? ["*"]).Select(method => new ApiEndpoint(
                e.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName,
                method,
                e.RoutePattern.RawText!,
                e.Metadata.GetOrderedMetadata<IAuthorizeData>().Any(a => a.Policy == AuthClaims.AdminPolicy) &&
                    e.Metadata.GetMetadata<IAllowAnonymous>() is null)))];

    public static IEnumerable<string> Problems(IReadOnlyList<ApiEndpoint> endpoints, IReadOnlyList<Probe> probes)
    {
        // Una petición sin cuentas ajenas solo prepara el estado para otras pruebas: no prueba nada.
        var probed = probes.Where(p => p.Strangers.Count > 0).Select(p => p.Endpoint).ToHashSet();
        var names = endpoints.Select(e => e.Name).OfType<string>().ToHashSet();

        foreach (var endpoint in endpoints.Where(e => e.Name is null))
            yield return $"{endpoint.Method} {endpoint.Route}: sin nombre (WithName): no se le puede seguir la pista";
        foreach (var endpoint in endpoints.Where(e => e.Name is { } name && !e.AdminOnly && !probed.Contains(name) && !OpenEndpoints.All.ContainsKey(name)))
            yield return $"{endpoint.Name} ({endpoint.Method} {endpoint.Route}): ni prueba de aislamiento (IsolationProbes) ni motivo para no tenerla (OpenEndpoints)";
        foreach (var name in probes.Select(p => p.Endpoint).Concat(OpenEndpoints.All.Keys).Where(n => !names.Contains(n)).Distinct())
            yield return $"{name}: ya no existe en la API; quitarlo de las pruebas";
        foreach (var name in probed.Where(OpenEndpoints.All.ContainsKey))
            yield return $"{name}: está a la vez en OpenEndpoints y en IsolationProbes";
        foreach (var endpoint in endpoints.Where(e => e.AdminOnly && e.Name is { } name && (probed.Contains(name) || OpenEndpoints.All.ContainsKey(name))))
            yield return $"{endpoint.Name}: es de administración (se prueba sola); quitarlo de las pruebas";
    }

    // Una ruta de verdad para un endpoint de administración: lo que vaya en cada parámetro da igual, la política responde
    // antes de leerlo.
    public static string Fill(string route) => RouteParameter().Replace(route, match => match.Groups["constraint"].Value switch
    {
        "guid" => Guid.NewGuid().ToString(),
        "int" or "long" => "1",
        _ => "x",
    });

    [GeneratedRegex(@"\{(?<name>[^}:?]+)(:(?<constraint>[^}?]+))?\??\}")]
    private static partial Regex RouteParameter();
}
