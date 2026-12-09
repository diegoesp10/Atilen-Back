using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using Atilen.Application.Abstractions.Videos;
using Atilen.Application.Videos.Analysis;
using Atilen.Hosting;
using Atilen.Infrastructure.Videos;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Atilen.Application.Tests.VideoAnalysis.Worker;

// La seguridad de /media/analyzer en el servidor: los enlaces firmados y las claves de los trabajadores.
public class AnalyzerSecurityTests
{
    [Fact]
    public void A_signed_link_is_valid_for_its_video_until_it_expires_and_survives_a_restart_with_the_same_key()
    {
        var now = new DateTimeOffset(2026, 12, 2, 10, 0, 0, TimeSpan.Zero);
        var video = Guid.NewGuid();
        const string secret = "clave-de-jwt-de-al-menos-treinta-y-dos-caracteres";
        var (expires, signature) = AnalysisWorld.LinkParts(Links(secret).Create(video, now.AddHours(6)));

        Assert.True(Links(secret).IsValid(video, expires, signature, now));
        Assert.False(Links("otra-clave-de-jwt-de-al-menos-treinta-y-dos-caracteres").IsValid(video, expires, signature, now));
        Assert.False(Links(secret).IsValid(video, expires, signature, now.AddHours(6).AddSeconds(1)));
        Assert.False(Links(secret).IsValid(video, expires, new string('0', 200), now));

        static AnalyzerVideoLinks Links(string key) => new(Options.Create(new Atilen.Infrastructure.Identity.JwtOptions { Key = key }));
    }

    [Fact]
    public async Task Only_a_key_whose_fingerprint_the_server_knows_gets_in_and_never_a_user_token()
    {
        var ok = await Authenticate($"Analyzer {LocalKey}", "EQUIPO-GPU:4242");
        Assert.True(ok.Succeeded);
        Assert.Equal(new AnalyzerCaller("local", "EQUIPO-GPU:4242"), ok.Principal!.AnalyzerCaller());

        Assert.False((await Authenticate("Analyzer otra-clave", "EQUIPO-GPU:4242")).Succeeded);
        Assert.False((await Authenticate("Analyzer " + new string('a', 300), null)).Succeeded);
        Assert.True((await Authenticate("Bearer eyJhbGciOiJIUzI1NiJ9.e30.x", null)).None);
        Assert.True((await Authenticate(null, null)).None);

        // Una cabecera de proceso rara no se cuela en el identificador del trabajador.
        Assert.Equal("local@desconocido:0", (await Authenticate($"Analyzer {LocalKey}", "equipo con espacios:1; otra")).Principal!.AnalyzerCaller().WorkerId);
    }

    private const string LocalKey = "tt-clave-de-pruebas-del-trabajador";

    private static async Task<AuthenticateResult> Authenticate(string? authorization, string? instance)
    {
        // La huella en mayúsculas también vale (la configuración la puede traer así).
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(LocalKey)));
        var analysis = new VideoAnalysisOptions { Workers = [new() { Name = "nube", KeyHash = "00" }, new() { Name = "local", KeyHash = hash }] };
        var handler = new AnalyzerAuthenticationHandler(new FixedMonitor<AuthenticationSchemeOptions>(new()), NullLoggerFactory.Instance, UrlEncoder.Default,
            new FixedMonitor<VideoAnalysisOptions>(analysis));
        var context = new DefaultHttpContext();
        if (authorization is not null) context.Request.Headers.Authorization = authorization;
        if (instance is not null) context.Request.Headers[AnalyzerProtocol.InstanceHeader] = instance;
        await handler.InitializeAsync(new AuthenticationScheme(AnalyzerProtocol.Scheme, null, typeof(AnalyzerAuthenticationHandler)), context);
        return await handler.AuthenticateAsync();
    }

    private sealed class FixedMonitor<T>(T value) : IOptionsMonitor<T>
    {
        public T CurrentValue => value;
        public T Get(string? name) => value;
        public IDisposable? OnChange(Action<T, string?> listener) => null;
    }
}
