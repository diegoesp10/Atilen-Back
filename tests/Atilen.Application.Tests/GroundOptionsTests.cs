using Atilen.Infrastructure.Grounds;

namespace Atilen.Application.Tests;

// La política de uso del servidor público de OpenStreetMap: un trabajo que se repite busca como mucho 4 veces por minuto.
// Con un Nominatim propio, el ritmo lo pone la configuración.
public class GroundOptionsTests
{
    [Fact]
    public void By_default_waits_15_seconds_between_searches_on_the_public_server()
    {
        var options = new GroundOptions();

        Assert.True(options.UsesPublicServer);
        Assert.Equal(TimeSpan.FromSeconds(15), options.Delay);
    }

    [Theory]
    [InlineData(-5)]
    [InlineData(0)]
    [InlineData(1100)]
    [InlineData(14_999)]
    public void The_public_server_never_goes_faster_than_its_policy_allows(int configured)
    {
        var options = new GroundOptions { BaseUrl = "https://Nominatim.OpenStreetMap.org", DelayMilliseconds = configured };

        Assert.Equal(GroundOptions.PublicServerMinDelay, options.Delay);
    }

    [Fact]
    public void A_slower_pace_is_kept()
    {
        var options = new GroundOptions { DelayMilliseconds = 60_000 };

        Assert.Equal(TimeSpan.FromMinutes(1), options.Delay);
    }

    [Fact]
    public void An_own_server_sets_its_own_pace()
    {
        var options = new GroundOptions { BaseUrl = "https://nominatim.example.com/", DelayMilliseconds = 1000 };

        Assert.False(options.UsesPublicServer);
        Assert.Equal(TimeSpan.FromSeconds(1), options.Delay);
    }
}
