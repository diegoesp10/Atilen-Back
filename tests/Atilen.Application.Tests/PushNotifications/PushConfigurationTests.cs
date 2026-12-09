using Atilen.Application.Push;
using Microsoft.Extensions.Configuration;

namespace Atilen.Application.Tests.PushNotifications;

// La configuración: solo los servicios push de los navegadores y las claves VAPID fuera del repositorio.
public class PushConfigurationTests
{
    [Theory]
    [InlineData("https://fcm.googleapis.com/fcm/send/x", true)]
    [InlineData("https://updates.push.services.mozilla.com/wpush/v2/x", true)]
    [InlineData("https://web.push.apple.com/QK1", true)]
    [InlineData("https://wns2-par02p.notify.windows.com/w/?token=x", true)]
    [InlineData("https://notfcm.googleapis.com/x", false)]
    [InlineData("https://fcm.googleapis.com.example.org/x", false)]
    [InlineData("https://192.168.1.10/push", false)]
    [InlineData("https://localhost/push", false)]
    public void Only_the_push_services_of_the_browsers_are_allowed(string endpoint, bool allowed) =>
        Assert.Equal(allowed, new PushOptions().IsAllowedHost(endpoint));

    // Las claves VAPID nunca están en el repositorio: ningún appsettings las trae y en Docker salen del .env del entorno.
    [Theory]
    [InlineData("Development")]
    [InlineData("FakeDatos")]
    [InlineData("Pilot")]
    [InlineData("Production")]
    public void The_vapid_keys_never_live_in_the_repository(string environment)
    {
        var api = ApiFolder();
        var push = new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(api, "appsettings.json"))
            .AddJsonFile(Path.Combine(api, $"appsettings.{environment}.json"))
            .Build().GetSection(PushOptions.SectionName).Get<PushOptions>()!;

        Assert.Equal("", push.PublicKey);
        Assert.Equal("", push.PrivateKey);
        var compose = File.ReadAllText(Path.Combine(api, "..", "..", "compose.yaml"));
        Assert.Contains("WebPush__PublicKey: \"${TT_VAPID_PUBLIC_KEY:-}\"", compose);
        Assert.Contains("WebPush__PrivateKey: \"${TT_VAPID_PRIVATE_KEY:-}\"", compose);
    }

    private static string ApiFolder()
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            var candidate = Path.Combine(folder.FullName, "src", "Atilen.Api");
            if (File.Exists(Path.Combine(candidate, "appsettings.json"))) return candidate;
        }
        throw new DirectoryNotFoundException("No se encuentra src/Atilen.Api subiendo desde la carpeta de los tests.");
    }
}
