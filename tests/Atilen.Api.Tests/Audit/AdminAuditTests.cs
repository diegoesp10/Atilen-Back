using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Atilen.Api.Tests.Support;

namespace Atilen.Api.Tests.Audit;

// Lo que hace el administrador queda en el registro de actividad (docs/datos-personales.md): su entrada y cada escritura
// de /api/admin que sale bien, con el resumen del endpoint y el método, la ruta y sus valores; lo que falla, no.
public class AdminAuditTests(ApiHost host) : IClassFixture<ApiHost>
{
    [SqlServerFact]
    public async Task The_admin_sign_in_and_each_successful_write_are_recorded()
    {
        using var client = host.CreateClient();
        using (var bad = await client.PostAsJsonAsync(new Uri("/api/admin/login", UriKind.Relative), new { userName = ApiHost.AdminUserName, password = "mala" }))
            Assert.Equal(HttpStatusCode.Unauthorized, bad.StatusCode);
        using (var login = await client.PostAsJsonAsync(new Uri("/api/admin/login", UriKind.Relative), new { userName = ApiHost.AdminUserName, password = host.AdminPassword }))
        {
            login.EnsureSuccessStatusCode();
            var token = JsonDocument.Parse(await login.Content.ReadAsStringAsync()).RootElement.GetProperty("accessToken").GetString();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        var type = new { label = "Rotura de prueba", averageDays = 20, sortOrder = 999, active = true };
        using (var created = await client.PostAsJsonAsync(new Uri("/api/admin/injury-types", UriKind.Relative), type))
            created.EnsureSuccessStatusCode();
        // El mismo nombre otra vez es un 409: no cambia nada y no se anota.
        using (var repeated = await client.PostAsJsonAsync(new Uri("/api/admin/injury-types", UriKind.Relative), type))
            Assert.Equal(HttpStatusCode.Conflict, repeated.StatusCode);

        var changes = await EntriesAsync(client, "AdminChange");
        var change = Assert.Single(changes);
        Assert.Equal(
            ("Añadir un tipo de lesión", "POST /api/admin/injury-types", "Admin"),
            (change.GetProperty("summary").GetString(), change.GetProperty("detail").GetString(), change.GetProperty("actorKind").GetString()));

        var signIns = await EntriesAsync(client, "AdminSignIn");
        Assert.Equal("Con usuario y contraseña", Assert.Single(signIns).GetProperty("summary").GetString());
        Assert.Single(await EntriesAsync(client, "AdminSignInFailed"));

        // Mirar el registro es una lectura: no deja rastro.
        Assert.Single(await EntriesAsync(client, "AdminChange"));
    }

    private static async Task<List<JsonElement>> EntriesAsync(HttpClient client, string action)
    {
        using var response = await client.GetAsync(new Uri($"/api/admin/audit?action={action}", UriKind.Relative));
        response.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return json.RootElement.GetProperty("entries").EnumerateArray().Select(e => e.Clone()).ToList();
    }
}
