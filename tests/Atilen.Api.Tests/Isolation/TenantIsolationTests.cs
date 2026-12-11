using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Atilen.Api.Tests.Support;

namespace Atilen.Api.Tests.Isolation;

public sealed class IsolationFixture : IAsyncLifetime
{
    public ApiHost Host { get; } = new();

    public World World { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        await ((IAsyncLifetime)Host).InitializeAsync();
        if (TestSql.Available) World = await WorldSeeder.SeedAsync(Host);
    }

    public Task DisposeAsync() => ((IAsyncLifetime)Host).DisposeAsync();
}

// Cada club y cada cuenta, solo en lo suyo (docs/aislamiento-entre-clubes.md).
public class TenantIsolationTests(IsolationFixture fixture) : IClassFixture<IsolationFixture>
{
    [SqlServerFact]
    public void Every_endpoint_is_admin_only_open_or_probed()
    {
        var problems = EndpointCoverage.Problems(EndpointCoverage.Endpoints(fixture.Host), IsolationProbes.All).ToList();
        Assert.True(problems.Count == 0, Report("Endpoints sin cubrir", problems));
    }

    [SqlServerFact]
    public async Task Admin_endpoints_refuse_every_other_account()
    {
        using var runner = new ProbeRunner(fixture.Host, fixture.World);
        var problems = new List<string>();
        foreach (var endpoint in EndpointCoverage.Endpoints(fixture.Host).Where(e => e.AdminOnly))
        {
            var request = new ProbeRequest(new HttpMethod(endpoint.Method), EndpointCoverage.Fill(endpoint.Route));
            foreach (var actor in new[] { Actor.Anonymous, Actor.ClubB, Actor.CoachB, Actor.PlayerB })
            {
                var (status, _, _) = await runner.SendAsync(actor, request);
                var expected = actor == Actor.Anonymous ? HttpStatusCode.Unauthorized : HttpStatusCode.Forbidden;
                if (status != expected)
                    problems.Add($"{endpoint.Name} ({endpoint.Method} {endpoint.Route}): {actor} recibe {(int)status} (debía ser {(int)expected})");
            }
        }
        Assert.True(problems.Count == 0, Report("Administración abierta", problems));
    }

    [SqlServerFact]
    public async Task No_account_of_another_club_reaches_what_is_not_its_own()
    {
        using var runner = new ProbeRunner(fixture.Host, fixture.World);
        await runner.RunAsync(IsolationProbes.All);
        Assert.True(runner.Failures.Count == 0, Report("Aislamiento", runner.Failures));
    }

    // «Descargar mis datos» sale del token: cada cuenta recibe su correo y su perfil, y ni rastro de las cuentas del otro
    // club; sin sesión, 401.
    [SqlServerFact]
    public async Task Each_account_downloads_only_its_own_data()
    {
        using var client = fixture.Host.CreateClient();
        string[] emailsA = ["club-a@aislamiento.test", "tecnico-a@aislamiento.test", "jugador-a@aislamiento.test"];
        string[] emailsB = ["club-b@aislamiento.test", "tecnico-b@aislamiento.test", "jugador-b@aislamiento.test"];
        (Actor Actor, string Email, string Profile, string Name, string[] Foreign)[] accounts =
        [
            (Actor.ClubB, emailsB[0], "club", WorldSeeder.ClubNames["B"], emailsA),
            (Actor.CoachB, emailsB[1], "coach", "Técnico B", emailsA),
            (Actor.PlayerB, emailsB[2], "player", "Jugador B", emailsA),
            (Actor.PlayerA, emailsA[2], "player", "Jugador A", emailsB),
        ];

        var problems = new List<string>();
        foreach (var (actor, email, profile, name, foreign) in accounts)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, "/api/auth/data");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", fixture.World.Tokens[actor]);
            using var response = await client.SendAsync(request);
            if (response.StatusCode != HttpStatusCode.OK || response.Content.Headers.ContentType?.MediaType != "application/zip")
            {
                problems.Add($"{actor}: {(int)response.StatusCode} {response.Content.Headers.ContentType}");
                continue;
            }

            using var zip = new ZipArchive(new MemoryStream(await response.Content.ReadAsByteArrayAsync()), ZipArchiveMode.Read);
            if (zip.GetEntry("LEEME.txt") is null) problems.Add($"{actor}: el ZIP no trae LEEME.txt");
            if (zip.GetEntry("datos.json") is not { } entry)
            {
                problems.Add($"{actor}: el ZIP no trae datos.json");
                continue;
            }

            string text;
            using (var reader = new StreamReader(entry.Open())) text = await reader.ReadToEndAsync();
            var root = JsonDocument.Parse(text).RootElement;
            if (root.GetProperty("account").GetProperty("email").GetString() != email)
                problems.Add($"{actor}: el correo de la cuenta no es el suyo");
            var nameProperty = profile == "club" ? "name" : "displayName";
            if (root.GetProperty(profile).ValueKind != JsonValueKind.Object || root.GetProperty(profile).GetProperty(nameProperty).GetString() != name)
                problems.Add($"{actor}: el perfil no es el suyo");
            problems.AddRange(foreign.Where(other => text.Contains(other, StringComparison.OrdinalIgnoreCase)).Select(other => $"{actor}: sale {other}"));

            // Los nombres salen resueltos desde la base: el club de cada plantilla y los equipos del club.
            var club = WorldSeeder.ClubNames[actor is Actor.PlayerA ? "A" : "B"];
            var named = profile == "club"
                ? root.GetProperty("clubTeams").EnumerateArray().Any(t => t.GetProperty("team").GetString() == club)
                : root.GetProperty("squads").EnumerateArray().Any(s => s.GetProperty("club").GetString() == club && s.GetProperty("team").GetString() == club);
            if (!named) problems.Add($"{actor}: no sale {club} con su nombre");
        }

        using var anonymous = await client.GetAsync(new Uri("/api/auth/data", UriKind.Relative));
        if (anonymous.StatusCode != HttpStatusCode.Unauthorized) problems.Add($"Sin sesión: {(int)anonymous.StatusCode}");

        Assert.True(problems.Count == 0, Report("Descargar mis datos", problems));
    }

    private static string Report(string title, List<string> problems) =>
        $"{title} ({problems.Count}):{Environment.NewLine}{string.Join(Environment.NewLine, problems.Select(p => "- " + p))}";
}
