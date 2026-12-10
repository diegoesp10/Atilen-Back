using System.Net.Http.Json;
using System.Text.Json;

namespace Atilen.Api.Tests.Isolation;

public sealed record ProbeRequest(HttpMethod Method, string Path, Func<HttpContent?>? Content = null);

public enum ProbeStage
{
    // El dueño lo hace antes que nadie: crea lo que usan las pruebas de después (y guarda su identificador).
    Setup,

    // El dueño lo hace al final, como control: si a él le sale, el «no» que recibe el otro club es por quién pide.
    Check,
}

// Una petición a un endpoint sobre algo del club B (o de una de sus cuentas): al dueño le tiene que salir y a las cuentas
// del club A y a quien no ha iniciado sesión, no (401, 403 o 404), sin cambiar nada en la base.
public sealed record Probe(string Endpoint, Actor Owner, Func<World, ProbeRequest> Request)
{
    public static readonly IReadOnlyList<Actor> OtherClub = [Actor.Anonymous, Actor.ClubA, Actor.CoachA, Actor.PlayerA];

    public ProbeStage Stage { get; init; } = ProbeStage.Check;

    public IReadOnlyList<Actor> Strangers { get; init; } = OtherClub;

    // Con lo que devuelve el dueño en Setup: el identificador de lo creado, para las pruebas de después.
    public Action<World, JsonElement>? Capture { get; init; }

    // Listas que responden a cualquiera con lo que puede ver: el dueño tiene que ver esto (un identificador de lo suyo) y
    // los demás pueden recibir 200, pero sin rastro de ello.
    public Func<World, string>? Secret { get; init; }

    // Cuando el dueño no puede completar la petición en las pruebas (un servicio apagado, un estado que no se puede sembrar):
    // vale que se pare en esta regla de negocio, que el caso de uso comprueba después del acceso. Los demás tienen que
    // quedarse antes, sin llegar a ella.
    public string? OwnerRule { get; init; }

    // Una regla de negocio con la que los demás también quedan fuera sin tocar nada de B (lo que piden es para lo suyo).
    public string? StrangerRule { get; init; }

    // Peticiones en lote que se quedan con lo de quien llama e ignoran lo demás: a los otros les sale bien, pero sin cambiar
    // nada de B (lo comprueba la huella de la base).
    public bool IgnoresOthers { get; init; }

    public static Probe Get(string endpoint, Actor owner, Func<World, string> path) =>
        new(endpoint, owner, world => new(HttpMethod.Get, path(world)));

    public static Probe Delete(string endpoint, Actor owner, Func<World, string> path) =>
        new(endpoint, owner, world => new(HttpMethod.Delete, path(world)));

    public static Probe Post(string endpoint, Actor owner, Func<World, string> path, Func<World, object>? body = null) =>
        new(endpoint, owner, world => new(HttpMethod.Post, path(world), Json(world, body)));

    public static Probe Put(string endpoint, Actor owner, Func<World, string> path, Func<World, object> body) =>
        new(endpoint, owner, world => new(HttpMethod.Put, path(world), Json(world, body)));

    public static Probe Upload(string endpoint, Actor owner, HttpMethod method, Func<World, string> path, SampleFile file, params (string Name, string Value)[] form) =>
        new(endpoint, owner, world => new(method, path(world), () => file.Content("file", form)));

    // Lo creado se guarda con este nombre: la propiedad de la respuesta que lo identifica.
    public Probe Creates(string key, string property = "id") => Creates(key, json => json.GetProperty(property));

    // Para las respuestas que devuelven la lista entera: pick encuentra lo creado (su «id») o directamente el identificador.
    public Probe Creates(string key, Func<JsonElement, JsonElement> pick) => this with
    {
        Stage = ProbeStage.Setup,
        Capture = (world, json) =>
        {
            var found = pick(json);
            world.Set(key, (found.ValueKind == JsonValueKind.Object ? found.GetProperty("id") : found).ToString());
        },
    };

    // El elemento de una lista JSON cuya propiedad vale eso.
    public static JsonElement Item(JsonElement list, string property, string value) =>
        list.EnumerateArray().First(e => e.TryGetProperty(property, out var v) && v.ToString() == value);

    // Lo hace el dueño antes que los demás, para que lo prueben con el estado que necesita (lo añadido que luego se quita).
    public Probe Prepares() => this with { Stage = ProbeStage.Setup };

    public Probe Shows(Func<World, string> secret) => this with { Secret = secret };

    public Probe OwnerStopsAt(string code) => this with { OwnerRule = code };

    public Probe StrangersStopAt(string code) => this with { StrangerRule = code };

    public Probe IgnoringOthers() => this with { IgnoresOthers = true };

    public Probe Only(params Actor[] strangers) => this with { Strangers = strangers };

    private static Func<HttpContent?>? Json(World world, Func<World, object>? body) =>
        body is null ? null : () => JsonContent.Create(body(world));
}
