using Atilen.Application.Videos.Analysis;

namespace Atilen.Application.Tests.VideoAnalysis.Worker;

internal sealed record SeenRequest(string Method, string Uri, string? Authorization, string? Instance, string? Range);

internal sealed class FakeServer(Func<HttpRequestMessage, int, HttpResponseMessage> respond) : HttpMessageHandler
{
    public Func<HttpRequestMessage, int, HttpResponseMessage> Respond = respond;
    public readonly List<SeenRequest> Seen = [];

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Seen.Add(new SeenRequest(request.Method.Method, request.RequestUri!.ToString(), request.Headers.Authorization?.ToString(),
            request.Headers.TryGetValues(AnalyzerProtocol.InstanceHeader, out var instance) ? instance.Single() : null, request.Headers.Range?.ToString()));
        return Task.FromResult(Respond(request, Seen.Count));
    }
}
