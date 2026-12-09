using System.Net.Http.Headers;
using Atilen.Application.Abstractions.FootballData;
using Atilen.Application.Jobs;
using Atilen.Infrastructure.FootballData;
using Atilen.Infrastructure.FootballData.Fake;
using Atilen.Infrastructure.FootballData.FutbolAsturiano;
using Atilen.Infrastructure.FootballData.JsonFiles;
using Atilen.Infrastructure.Jobs;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Atilen.Infrastructure;

internal static class FootballDataRegistration
{
    public static void AddFootballData(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<FootballDataOptions>()
            .Bind(configuration.GetSection(FootballDataOptions.SectionName));

        var provider = configuration[$"{FootballDataOptions.SectionName}:Provider"] ?? FootballDataOptions.FutbolAsturianoProvider;

        switch (provider.Trim().ToLowerInvariant())
        {
            case FootballDataOptions.FakeProvider:
                services.AddSingleton<IFootballDataProvider, FakeFootballDataProvider>();
                break;

            case FootballDataOptions.JsonFilesProvider:
                services.AddSingleton<IFootballDataProvider, JsonFileFootballDataProvider>();
                break;

            default:
                // Una instancia por ámbito (sincronización): cachea catálogos de temporada, estadios, posiciones y jugadores.
                services.AddHttpClient<FutbolAsturianoFootballDataProvider>((sp, client) =>
                {
                    var settings = sp.GetRequiredService<IOptions<FootballDataOptions>>().Value.FutbolAsturiano;
                    client.BaseAddress = new Uri(settings.BaseUrl.EndsWith('/') ? settings.BaseUrl : settings.BaseUrl + "/");
                    client.Timeout = TimeSpan.FromSeconds(30);
                    client.DefaultRequestHeaders.UserAgent.ParseAdd(settings.UserAgent);
                    client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
                }).LogScrapes("futbolasturiano");
                services.AddScoped<IFootballDataProvider>(sp => sp.GetRequiredService<FutbolAsturianoFootballDataProvider>());
                break;
        }

        // Trabajos en segundo plano: cuándo tocan, su historial y el lanzamiento a mano desde /jobs.
        services.AddSingleton<JobScheduler>();
        services.AddScoped<IJobsMonitor, JobsMonitor>();
        services.AddScoped<IJobRunHistory, JobRunHistory>();
        services.AddScoped<Atilen.Application.Search.ISearchCorpusSource, Search.SearchCorpusSource>();

        // Actas oficiales: cola en memoria (el proceso que la consume va en AddBackgroundWork).
        services.AddSingleton<Atilen.Infrastructure.OfficialSheets.OfficialSheetQueue>();
        services.AddSingleton<Atilen.Application.OfficialSheets.IOfficialSheetQueue>(sp => sp.GetRequiredService<Atilen.Infrastructure.OfficialSheets.OfficialSheetQueue>());
        services.AddSingleton<Atilen.Application.OfficialSheets.ISheetDownloadSignal>(sp => sp.GetRequiredService<Atilen.Infrastructure.OfficialSheets.OfficialSheetQueue>());
        services.AddScoped<Atilen.Application.OfficialSheets.ISheetDownloadStore, Atilen.Infrastructure.OfficialSheets.SheetDownloadStore>();
    }
}
