using System.Buffers.Text;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace Atilen.Api.Tests.Support;

// La API de verdad (Program, en Development como en Visual Studio) sobre dos bases y una carpeta solo suyas, sin los
// trabajos en segundo plano (ni descargas de las webs ni correos que salgan) y sin el límite de llamadas por IP: todas
// las peticiones de las pruebas llegan desde la misma. Las cadenas se leen al registrar los servicios, antes de que
// WebApplicationFactory pueda cambiar la configuración, así que van como variables de entorno del proceso.
public sealed class ApiHost : WebApplicationFactory<Program>, IAsyncLifetime
{
    public ApiHost()
    {
        Database = TestSql.NewName("Api");
        RealDataDatabase = TestSql.NewName("ApiReal");
        Folder = Path.Combine(Path.GetTempPath(), "atilen-api-tests", Database);
        AdminPassword = $"Ad-{Convert.ToHexString(RandomNumberGenerator.GetBytes(12))}!";
        foreach (var (key, value) in Settings())
            Environment.SetEnvironmentVariable(key.Replace(":", "__", StringComparison.Ordinal), value);
    }

    public string Database { get; }

    public string RealDataDatabase { get; }

    public string Folder { get; }

    public string AdminPassword { get; }

    public const string AdminUserName = "admin-pruebas";

    private Dictionary<string, string> Settings() => new()
    {
        ["ConnectionStrings:Default"] = TestSql.For(Database),
        ["ConnectionStrings:RealData"] = TestSql.For(RealDataDatabase),
        ["RealData:Ingest"] = "false",
        ["Throttling:Enabled"] = "false",
        ["OfficialSheets:Enabled"] = "false",
        ["Analysis:Enabled"] = "false",
        ["Backup:Enabled"] = "false",
        ["Registration:ClubInviteRequired"] = "false",
        ["Licensing:Provider"] = "mock",
        ["Email:Provider"] = "folder",
        ["Email:Folder"] = Path.Combine(Folder, "mail"),
        ["DataProtection:KeysDirectory"] = Path.Combine(Folder, "keys"),
        ["Crests:Directory"] = Path.Combine(Folder, "crests"),
        ["Crests:PhotosDirectory"] = Path.Combine(Folder, "photos"),
        ["InjuryDocuments:Directory"] = Path.Combine(Folder, "medical"),
        ["QualificationDocuments:Directory"] = Path.Combine(Folder, "qualifications"),
        ["Videos:Directory"] = Path.Combine(Folder, "videos"),
        ["Admin:UserName"] = AdminUserName,
        ["Admin:Email"] = "admin@pruebas.test",
        ["Admin:Password"] = AdminPassword,
        ["Admin:RequireMfa"] = "false",
        ["WebPush:PublicKey"] = PushKeys.Public,
        ["WebPush:PrivateKey"] = PushKeys.Private,
        ["WebPush:Subject"] = "mailto:avisos@pruebas.test",
    };

    // Claves VAPID nuevas en cada ejecución (P-256 en base64url: 65 bytes la pública, 32 la privada): con ellas los
    // dispositivos se pueden dar de alta; no se manda ningún aviso, porque no hay trabajos en segundo plano.
    private static class PushKeys
    {
        private static readonly ECParameters Key = ECDsa.Create(ECCurve.NamedCurves.nistP256).ExportParameters(includePrivateParameters: true);

        public static string Public { get; } = Base64Url.EncodeToString([0x04, .. Key.Q.X!, .. Key.Q.Y!]);

        public static string Private { get; } = Base64Url.EncodeToString(Key.D!);
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(Environments.Development);
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IHostedService>();
            services.AddSingleton<EndpointRecorder>();
            services.AddTransient<IStartupFilter, EndpointRecorder.StartupFilter>();
        });
    }

    public EndpointRecorder Recorder => Services.GetRequiredService<EndpointRecorder>();

    public async Task InitializeAsync()
    {
        // Sin SQL Server para las pruebas se saltan todas, pero xUnit crea igual sus clases compartidas: la API no arranca
        // y no se crea ninguna base.
        if (!TestSql.Available) return;
        await TestSql.SweepOrphansAsync();
        // Arranca la API: aplica las migraciones de las dos bases (las crea) y da de alta al administrador.
        _ = Server;
    }

    async Task IAsyncLifetime.DisposeAsync()
    {
        await base.DisposeAsync();
        if (TestSql.Available)
        {
            await TestSql.DropAsync(Database);
            await TestSql.DropAsync(RealDataDatabase);
        }
        try
        {
            if (Directory.Exists(Folder)) Directory.Delete(Folder, recursive: true);
        }
        catch (IOException)
        {
            // Algún fichero aún abierto: es una carpeta temporal, el sistema la limpiará.
        }
    }
}
