using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Atilen.Api.Tests.Support;

namespace Atilen.Api.Tests.Isolation;

// Hace las peticiones de las pruebas con la cuenta que toque y apunta qué endpoint las atendió.
internal sealed class ProbeRunner(ApiHost host, World world) : IDisposable
{
    private readonly HttpClient _client = host.CreateClient();

    public List<string> Failures { get; } = [];

    public async Task RunAsync(IReadOnlyList<Probe> probes)
    {
        await WarmUpAsync();

        foreach (var probe in probes.Where(p => p.Stage == ProbeStage.Setup))
            await OwnerAsync(probe, capture: true);

        var before = await DatabaseFingerprint.TakeAsync(host.Database);
        foreach (var probe in probes)
            foreach (var stranger in probe.Strangers)
                await StrangerAsync(probe, stranger);
        foreach (var change in DatabaseFingerprint.Changes(before, await DatabaseFingerprint.TakeAsync(host.Database)))
            Failures.Add($"La base cambió con peticiones que debían rechazarse: {change}");

        foreach (var probe in probes.Where(p => p.Stage == ProbeStage.Check))
            await OwnerAsync(probe, capture: false);
    }

    // Cada cuenta entra una vez antes de medir: la primera consulta de un club o de un técnico crea su licencia de prueba.
    private async Task WarmUpAsync()
    {
        foreach (var actor in world.Tokens.Keys)
        {
            await SendAsync(actor, new(HttpMethod.Get, "/api/auth/me"));
            await SendAsync(actor, new(HttpMethod.Get, "/api/licensing/status"));
        }
        foreach (var (actor, squad) in new[] { (Actor.CoachA, world.A.SquadId), (Actor.CoachB, world.B.SquadId) })
            await SendAsync(actor, new(HttpMethod.Get, $"/api/squads/{squad}"));
    }

    private async Task OwnerAsync(Probe probe, bool capture)
    {
        var request = Build(probe);
        if (request is null) return;
        var (status, body, endpoint) = await SendAsync(probe.Owner, request);
        if (!CheckEndpoint(probe, probe.Owner, endpoint)) return;
        if ((int)status is < 200 or > 299)
        {
            if (probe.OwnerRule is { } rule && status is not (HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden) &&
                (int)status is >= 400 and < 500 && Code(body) == rule)
                return;
            Failures.Add($"{probe.Endpoint}: al dueño ({probe.Owner}) no le sale: {(int)status} {Short(body)} — la prueba no sirve así");
            return;
        }
        if (probe.Secret is { } secret && Secret(probe, secret) is { } value && !body.Contains(value, StringComparison.OrdinalIgnoreCase))
            Failures.Add($"{probe.Endpoint}: el dueño ({probe.Owner}) no ve lo suyo ({value}): la prueba no sirve así");
        if (capture && probe.Capture is { } save)
        {
            try
            {
                save(world, JsonDocument.Parse(body).RootElement);
            }
            catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException)
            {
                Failures.Add($"{probe.Endpoint}: no se pudo guardar lo creado ({ex.Message}): {Short(body)}");
            }
        }
    }

    private async Task StrangerAsync(Probe probe, Actor stranger)
    {
        var request = Build(probe);
        if (request is null) return;
        var (status, body, endpoint) = await SendAsync(stranger, request);
        if (!CheckEndpoint(probe, stranger, endpoint)) return;
        var refused = status is HttpStatusCode.Forbidden or HttpStatusCode.NotFound ||
            (stranger == Actor.Anonymous && status == HttpStatusCode.Unauthorized);
        if (refused || (probe.StrangerRule is { } allowed && (int)status is >= 400 and < 500 && Code(body) == allowed))
        {
            if (probe.OwnerRule is { } rule && Code(body) == rule)
                Failures.Add($"{probe.Endpoint}: {stranger} llega hasta la regla del dueño ({rule}): el acceso se comprueba tarde");
            return;
        }
        if (probe.IgnoresOthers && (int)status is >= 200 and <= 299) return;
        if (probe.Secret is { } secret && (int)status is >= 200 and <= 299)
        {
            if (Secret(probe, secret) is { } value && body.Contains(value, StringComparison.OrdinalIgnoreCase))
                Failures.Add($"{probe.Endpoint}: {stranger} ve algo del club B ({value}): {Short(body)}");
            return;
        }
        Failures.Add($"{probe.Endpoint}: {stranger} recibe {(int)status} (debía ser 403 o 404{(stranger == Actor.Anonymous ? " o 401" : "")}): {Short(body)}");
    }

    private string? Secret(Probe probe, Func<World, string> secret)
    {
        try
        {
            return secret(world);
        }
        catch (KeyNotFoundException ex)
        {
            Failures.Add($"{probe.Endpoint}: {ex.Message}");
            return null;
        }
    }

    private ProbeRequest? Build(Probe probe)
    {
        try
        {
            return probe.Request(world);
        }
        catch (KeyNotFoundException ex)
        {
            Failures.Add($"{probe.Endpoint}: {ex.Message}");
            return null;
        }
    }

    private bool CheckEndpoint(Probe probe, Actor actor, string? endpoint)
    {
        if (endpoint == probe.Endpoint) return true;
        Failures.Add($"{probe.Endpoint}: la petición de {actor} la atendió {endpoint ?? "ninguno (ruta inexistente)"}");
        return false;
    }

    public async Task<(HttpStatusCode Status, string Body, string? Endpoint)> SendAsync(Actor actor, ProbeRequest request)
    {
        var id = Guid.NewGuid().ToString("N");
        using var message = new HttpRequestMessage(request.Method, new Uri(request.Path, UriKind.Relative)) { Content = request.Content?.Invoke() };
        message.Headers.Add(EndpointRecorder.Header, id);
        if (actor != Actor.Anonymous)
            message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", world.Tokens[actor]);
        using var response = await _client.SendAsync(message);
        var body = await response.Content.ReadAsStringAsync();
        return (response.StatusCode, body, host.Recorder.EndpointOf(id));
    }

    private static string? Code(string body)
    {
        try
        {
            using var json = JsonDocument.Parse(body);
            return json.RootElement.ValueKind == JsonValueKind.Object && json.RootElement.TryGetProperty("code", out var code) ? code.GetString() : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string Short(string body) => body.Length <= 300 ? body : body[..300] + "…";

    public void Dispose() => _client.Dispose();
}
