using System.Collections.Concurrent;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Atilen.Api.Tests.Support;

// Qué endpoint atendió cada petición marcada con la cabecera X-Probe: así cada prueba comprueba que dio en el endpoint que
// dice probar, y no en otro con una ruta parecida. Si el caso de uso lanzó (un 403 o un 404 de la aplicación), el
// manejador de excepciones quita el endpoint de la petición y lo deja en IExceptionHandlerFeature.
public sealed class EndpointRecorder
{
    public const string Header = "X-Probe";

    private readonly ConcurrentDictionary<string, string> _endpoints = new();

    public string? EndpointOf(string probe) => _endpoints.TryGetValue(probe, out var name) ? name : null;

    private void Record(HttpContext context)
    {
        var endpoint = context.GetEndpoint() ?? context.Features.Get<IExceptionHandlerFeature>()?.Endpoint;
        if (context.Request.Headers[Header] is [{ } probe] && endpoint?.Metadata.GetMetadata<IEndpointNameMetadata>() is { } name)
            _endpoints[probe] = name.EndpointName;
    }

    internal sealed class StartupFilter(EndpointRecorder recorder) : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use(async (context, call) =>
            {
                try
                {
                    await call(context);
                }
                finally
                {
                    recorder.Record(context);
                }
            });
            next(app);
        };
    }
}
