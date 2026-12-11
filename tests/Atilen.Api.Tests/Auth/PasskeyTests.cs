using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Atilen.Api.Tests.Support;
using Atilen.Application.Abstractions.Identity;
using Atilen.Domain.Audit;
using Atilen.Domain.Players;
using Atilen.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Atilen.Api.Tests.Auth;

public sealed class PasskeyFixture : IAsyncLifetime
{
    public ApiHost Host { get; } = new();

    public async Task InitializeAsync() => await ((IAsyncLifetime)Host).InitializeAsync();

    public Task DisposeAsync() => ((IAsyncLifetime)Host).DisposeAsync();
}

// Entrar con huella o cara de punta a punta, con la API y la base de verdad y un dispositivo hecho a mano
// (SoftwareAuthenticator): el alta pide la contraseña, la entrada no pide nada más que la firma del dispositivo, y lo que
// WebAuthn exige (la web, el dominio, el reto de un solo uso) se comprueba de verdad. Cada prueba siembra sus cuentas.
public class PasskeyTests(PasskeyFixture fixture) : IClassFixture<PasskeyFixture>
{
    private const string Password = "Huella-2026!pruebas";
    private const string Origin = "http://localhost";

    [SqlServerFact]
    public async Task A_device_added_with_the_password_signs_in_without_it()
    {
        var account = await SeedPlayerAsync("entra");
        using var client = fixture.Host.CreateClient();
        var token = await LoginAsync(client, account.Email);
        using var device = new SoftwareAuthenticator();

        // Sin la contraseña de la cuenta no se empieza el alta.
        using (var wrong = await SendAsync(client, HttpMethod.Post, "/api/auth/passkeys/registration/options", new { password = "otra-cosa" }, token))
            Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);

        var registration = await OptionsAsync(client, "/api/auth/passkeys/registration/options", new { password = Password }, token);
        var options = registration.GetProperty("options");
        Assert.Equal("localhost", options.GetProperty("rp").GetProperty("id").GetString());
        Assert.Equal("required", options.GetProperty("authenticatorSelection").GetProperty("userVerification").GetString());
        Assert.Equal("required", options.GetProperty("authenticatorSelection").GetProperty("residentKey").GetString());

        var credential = device.Create(options, Origin);
        var challengeId = registration.GetProperty("challengeId").GetString()!;
        using (var added = await SendAsync(client, HttpMethod.Post, "/api/auth/passkeys", new { challengeId, credential, name = "  Móvil de pruebas " }, token))
        {
            Assert.Equal(HttpStatusCode.OK, added.StatusCode);
            var passkey = await added.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(device.Id, passkey.GetProperty("id").GetString());
            Assert.Equal("Móvil de pruebas", passkey.GetProperty("name").GetString());
            Assert.True(passkey.GetProperty("synced").GetBoolean());
        }

        // El reto ya se ha usado: la misma respuesta no da de alta nada más.
        Assert.Equal("auth.passkey_expired", await RefusedAsync(client, HttpMethod.Post, "/api/auth/passkeys", new { challengeId, credential }, token, HttpStatusCode.Conflict));

        // Entrar: sin email ni contraseña, solo la firma del dispositivo; la sesión es como la del login.
        string fresh;
        var signIn = await OptionsAsync(client, "/api/auth/passkeys/sign-in/options", new { });
        Assert.Equal("required", signIn.GetProperty("options").GetProperty("userVerification").GetString());
        using (var entered = await SignInAsync(client, signIn, device.Get(signIn.GetProperty("options"), Origin)))
        {
            Assert.Equal(HttpStatusCode.OK, entered.StatusCode);
            Assert.Contains(entered.Headers.GetValues("Set-Cookie"), c => c.StartsWith("tt.refresh=", StringComparison.Ordinal));
            fresh = (await entered.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("accessToken").GetString()!;
        }

        using (var me = await SendAsync(client, HttpMethod.Get, "/api/auth/me", null, fresh))
        {
            Assert.Equal(HttpStatusCode.OK, me.StatusCode);
            Assert.Equal(account.PlayerId, (await me.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("player").GetProperty("id").GetGuid());
        }

        using (var list = await SendAsync(client, HttpMethod.Get, "/api/auth/passkeys", null, fresh))
            Assert.Equal(device.Id, Assert.Single((await list.Content.ReadFromJsonAsync<JsonElement>()).EnumerateArray()).GetProperty("id").GetString());

        await using var scope = fixture.Host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var stored = await db.UserPasskeys.AsNoTracking().SingleAsync(p => p.UserId == account.UserId);
        Assert.Equal(1u, stored.Data.SignCount);
        Assert.True(await db.AuditEntries.AnyAsync(a => a.ActorUserId == account.UserId && a.Action == AuditAction.PasskeyAdded));
    }

    // Lo que WebAuthn pide al servidor: la respuesta es de esta web y de este dominio, y el reto vale una vez.
    [SqlServerFact]
    public async Task A_signature_for_another_site_or_a_used_challenge_does_not_sign_in()
    {
        var account = await SeedPlayerAsync("ajena");
        using var client = fixture.Host.CreateClient();
        using var device = await AddDeviceAsync(client, await LoginAsync(client, account.Email));

        var otherOrigin = await OptionsAsync(client, "/api/auth/passkeys/sign-in/options", new { });
        Assert.Equal("auth.passkey_invalid", await RefusedSignInAsync(client, otherOrigin, device.Get(otherOrigin.GetProperty("options"), "https://atilen.example.test")));

        var otherDomain = await OptionsAsync(client, "/api/auth/passkeys/sign-in/options", new { });
        Assert.Equal("auth.passkey_invalid", await RefusedSignInAsync(client, otherDomain, device.Get(otherDomain.GetProperty("options"), Origin, rpId: "atilen.example.test")));

        var once = await OptionsAsync(client, "/api/auth/passkeys/sign-in/options", new { });
        var credential = device.Get(once.GetProperty("options"), Origin);
        using (var first = await SignInAsync(client, once, credential))
            Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal("auth.passkey_expired", await RefusedSignInAsync(client, once, credential, HttpStatusCode.Conflict));
    }

    // Cada cuenta solo ve, renombra y quita sus dispositivos; uno quitado ya no entra.
    [SqlServerFact]
    public async Task Each_account_manages_only_its_own_devices()
    {
        var owner = await SeedPlayerAsync("duena");
        var stranger = await SeedPlayerAsync("extrana");
        using var client = fixture.Host.CreateClient();
        var ownerToken = await LoginAsync(client, owner.Email);
        var strangerToken = await LoginAsync(client, stranger.Email);
        using var device = await AddDeviceAsync(client, ownerToken);
        var path = $"/api/auth/passkeys/{device.Id}";

        using (var list = await SendAsync(client, HttpMethod.Get, "/api/auth/passkeys", null, strangerToken))
            Assert.Empty((await list.Content.ReadFromJsonAsync<JsonElement>()).EnumerateArray());
        Assert.Equal("auth.passkey_not_found", await RefusedAsync(client, HttpMethod.Put, $"{path}/name", new { name = "Mío" }, strangerToken, HttpStatusCode.NotFound));
        Assert.Equal("auth.passkey_not_found", await RefusedAsync(client, HttpMethod.Delete, path, null, strangerToken, HttpStatusCode.NotFound));

        using (var renamed = await SendAsync(client, HttpMethod.Put, $"{path}/name", new { name = "Tablet" }, ownerToken))
            Assert.Equal("Tablet", (await renamed.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("name").GetString());
        using (var removed = await SendAsync(client, HttpMethod.Delete, path, null, ownerToken))
            Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);

        var signIn = await OptionsAsync(client, "/api/auth/passkeys/sign-in/options", new { });
        Assert.Equal("auth.passkey_invalid", await RefusedSignInAsync(client, signIn, device.Get(signIn.GetProperty("options"), Origin)));
        Assert.Equal("auth.passkey_not_found", await RefusedAsync(client, HttpMethod.Delete, "/api/auth/passkeys/no-es-base64!", null, ownerToken, HttpStatusCode.NotFound));
    }

    // Un reto de alta es de la cuenta que lo pidió: otra no lo puede usar para colarse su dispositivo.
    [SqlServerFact]
    public async Task A_registration_challenge_belongs_to_the_account_that_asked()
    {
        var owner = await SeedPlayerAsync("reto");
        var stranger = await SeedPlayerAsync("otroreto");
        using var client = fixture.Host.CreateClient();
        var registration = await OptionsAsync(client, "/api/auth/passkeys/registration/options", new { password = Password }, await LoginAsync(client, owner.Email));
        using var device = new SoftwareAuthenticator();

        var body = new { challengeId = registration.GetProperty("challengeId").GetString(), credential = device.Create(registration.GetProperty("options"), Origin) };
        Assert.Equal("auth.passkey_expired", await RefusedAsync(client, HttpMethod.Post, "/api/auth/passkeys", body, await LoginAsync(client, stranger.Email), HttpStatusCode.Conflict));
    }

    // ------------------------------------------------------------ apoyo

    private sealed record SeededAccount(Guid UserId, string Email, Guid PlayerId);

    private async Task<SeededAccount> SeedPlayerAsync(string key)
    {
        await using var scope = fixture.Host.Services.CreateAsyncScope();
        var identity = scope.ServiceProvider.GetRequiredService<IIdentityService>();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var email = $"jugador-{key}@huella.test";
        var userId = await identity.CreateUserAsync(email, Password, default);
        await identity.ConfirmUserAsync(userId, default);
        var player = Player.Register(userId, $"Jugador {key}", Position.Midfielder, new DateOnly(2001, 5, 4), DateTimeOffset.UtcNow);
        db.Add(player);
        await db.SaveChangesAsync();
        return new SeededAccount(userId, email, player.Id);
    }

    private static async Task<SoftwareAuthenticator> AddDeviceAsync(HttpClient client, string token)
    {
        var registration = await OptionsAsync(client, "/api/auth/passkeys/registration/options", new { password = Password }, token);
        var device = new SoftwareAuthenticator();
        var body = new { challengeId = registration.GetProperty("challengeId").GetString(), credential = device.Create(registration.GetProperty("options"), Origin) };
        using var response = await SendAsync(client, HttpMethod.Post, "/api/auth/passkeys", body, token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return device;
    }

    private static async Task<JsonElement> OptionsAsync(HttpClient client, string path, object body, string? token = null)
    {
        using var response = await SendAsync(client, HttpMethod.Post, path, body, token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static Task<HttpResponseMessage> SignInAsync(HttpClient client, JsonElement options, JsonObject credential) =>
        SendAsync(client, HttpMethod.Post, "/api/auth/passkeys/sign-in", new { challengeId = options.GetProperty("challengeId").GetString(), credential, rememberMe = false });

    private static async Task<string?> RefusedSignInAsync(HttpClient client, JsonElement options, JsonObject credential, HttpStatusCode status = HttpStatusCode.Unauthorized)
    {
        using var response = await SignInAsync(client, options, credential);
        return await CodeAsync(response, status);
    }

    private static async Task<string?> RefusedAsync(HttpClient client, HttpMethod method, string path, object? body, string token, HttpStatusCode status)
    {
        using var response = await SendAsync(client, method, path, body, token);
        return await CodeAsync(response, status);
    }

    private static async Task<string?> CodeAsync(HttpResponseMessage response, HttpStatusCode status)
    {
        Assert.Equal(status, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString();
    }

    private static async Task<string> LoginAsync(HttpClient client, string email)
    {
        using var response = await SendAsync(client, HttpMethod.Post, "/api/auth/login", new { email, password = Password, rememberMe = false });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("accessToken").GetString()!;
    }

    // Como el navegador: toda petición de la web lleva su Origin, que es con lo que Identity compara el de la firma.
    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, HttpMethod method, string path, object? body, string? token = null)
    {
        using var request = new HttpRequestMessage(method, new Uri(path, UriKind.Relative));
        request.Headers.Add("Origin", Origin);
        if (token is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (body is not null) request.Content = JsonContent.Create(body);
        return await client.SendAsync(request);
    }
}
