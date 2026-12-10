using Atilen.Application.Abstractions.Coaches;
using Atilen.Application.Abstractions.Medical;
using Atilen.Application.Abstractions.OfficialSheets;
using Atilen.Application.Abstractions.Teams;
using Atilen.Domain.Common.Errors;
using Atilen.Infrastructure.Coaches;
using Atilen.Infrastructure.Jobs;
using Atilen.Infrastructure.Medical;
using Atilen.Infrastructure.OfficialSheets.Asturfutbol;
using Atilen.Infrastructure.Persistence.Stores;
using Atilen.Infrastructure.RealData;
using Atilen.Infrastructure.Security;
using Atilen.Infrastructure.Teams;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Atilen.Infrastructure;

internal static class OfficialSheetsRegistration
{
    public static void AddOfficialSheets(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton<IAsturfutbolRequestStore, SqlAsturfutbolRequestStore>();
        services.AddSingleton<AsturfutbolRequestGate>();
        services.AddSingleton<AsturfutbolSession>();
        services.AddOptions<OfficialSheetOptions>()
            .Bind(configuration.GetSection(OfficialSheetOptions.SectionName));

        // Cookie compartida; los saltos de sesión también pasan por el control persistente de peticiones.
        services.AddHttpClient<AsturfutbolClient>((sp, client) =>
            {
                var settings = sp.GetRequiredService<IOptions<OfficialSheetOptions>>().Value.Asturfutbol;
                client.BaseAddress = new Uri(settings.BaseUrl.EndsWith('/') ? settings.BaseUrl : settings.BaseUrl + "/");
                client.Timeout = TimeSpan.FromSeconds(40);
                client.DefaultRequestHeaders.UserAgent.ParseAdd(settings.UserAgent);
                client.DefaultRequestHeaders.Accept.ParseAdd("text/html,application/xhtml+xml");
            })
            .ConfigurePrimaryHttpMessageHandler(sp => new HttpClientHandler
            {
                UseCookies = true,
                CookieContainer = sp.GetRequiredService<AsturfutbolSession>().Cookies,
                AllowAutoRedirect = false,
                AutomaticDecompression = System.Net.DecompressionMethods.All,
            })
            .SetHandlerLifetime(Timeout.InfiniteTimeSpan)
            .LogScrapes(AsturfutbolOfficialSheetProvider.Name);

        services.AddScoped<IOfficialSheetProvider, AsturfutbolOfficialSheetProvider>();
        services.AddScoped<ITeamProfileProvider, AsturfutbolTeamProfileProvider>();
        // Fichas de jugadores de la federación de cada comunidad: una fuente por federación (hoy, la asturiana).
        services.AddScoped<Atilen.Application.Abstractions.Federations.IFederationRosterSource, AsturfutbolRosterSource>();

        // Webs del acta pública (OfficialSheets:Sources): hoy solo la federación.
        services.AddOptions<Atilen.Application.OfficialSheets.PublicSheetOptions>()
            .Bind(configuration.GetSection(Atilen.Application.OfficialSheets.PublicSheetOptions.SectionName));

        services.AddOptions<CrestOptions>()
            .Bind(configuration.GetSection(CrestOptions.SectionName));
        // Los escudos que se descargan van a la base de datos reales; los de los clubes y los que se sirven, a ficheros.
        services.AddSingleton<FileSystemCrestStorage>();
        services.AddScoped<ICrestStorage>(sp => sp.GetRequiredService<DatabaseTarget>().RealData
            ? ActivatorUtilities.CreateInstance<RealDataCrestStorage>(sp)
            : sp.GetRequiredService<FileSystemCrestStorage>());
        services.AddSingleton<ICrestThumbnails, CrestThumbnails>();
        services.AddSingleton<IPlayerPhotoStorage, FileSystemPlayerPhotoStorage>();
        services.AddOptions<InjuryDocumentOptions>()
            .Bind(configuration.GetSection(InjuryDocumentOptions.SectionName));
        services.AddSingleton<IInjuryDocumentStorage, FileSystemInjuryDocumentStorage>();
        services.AddOptions<QualificationDocumentOptions>()
            .Bind(configuration.GetSection(QualificationDocumentOptions.SectionName));
        services.AddSingleton<IQualificationDocumentStorage, FileSystemQualificationDocumentStorage>();
        services.AddScoped<IErrorMessageStore, ErrorMessageStore>();

        // Límite de llamadas por IP y por endpoint con bloqueos crecientes (el middleware vive en Hosting).
        services.AddOptions<ThrottlingOptions>().Bind(configuration.GetSection(ThrottlingOptions.SectionName));
        services.AddSingleton<ClientThrottle>();
        services.AddHttpClient<ICrestDownloader, HttpCrestDownloader>(client =>
        {
            client.Timeout = TimeSpan.FromSeconds(30);
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Atilen/1.0 (+https://github.com/diegoesp10/Atilen-Back)");
            client.DefaultRequestHeaders.Accept.ParseAdd("image/*");
        })
        .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
        {
            ConnectCallback = Atilen.Infrastructure.Teams.PublicAddressConnector.ConnectAsync,
            MaxAutomaticRedirections = 3,
        })
        .LogScrapes("escudos");
    }
}
