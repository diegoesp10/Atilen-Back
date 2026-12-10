using System.Net;
using Atilen.Api.Tests.Support;

namespace Atilen.Api.Tests.Isolation;

public sealed class IsolationFixture : IAsyncLifetime
{
    public ApiHost Host { get; } = new();

    public World World { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        await ((IAsyncLifetime)Host).InitializeAsync();
        World = await WorldSeeder.SeedAsync(Host);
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

    private static string Report(string title, List<string> problems) =>
        $"{title} ({problems.Count}):{Environment.NewLine}{string.Join(Environment.NewLine, problems.Select(p => "- " + p))}";
}
