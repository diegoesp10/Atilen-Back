using System.Net.Http.Headers;
using Atilen.Infrastructure.Jobs;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace Atilen.Infrastructure;

internal static class GroundsRegistration
{
    // Campos de fútbol: su ubicación se busca en OpenStreetMap (Nominatim) y la llamada queda apuntada como las demás webs.
    public static void AddGrounds(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<Atilen.Infrastructure.Grounds.GroundOptions>().Bind(configuration.GetSection(Atilen.Infrastructure.Grounds.GroundOptions.SectionName));
        services.AddScoped<Atilen.Domain.Grounds.IGroundStore, Atilen.Infrastructure.Grounds.GroundStore>();
        services.AddHttpClient<Atilen.Application.Grounds.IGroundLocator, Atilen.Infrastructure.Grounds.NominatimGroundLocator>((sp, client) =>
        {
            var settings = sp.GetRequiredService<IOptions<Atilen.Infrastructure.Grounds.GroundOptions>>().Value;
            client.BaseAddress = new Uri(settings.BaseUrl.EndsWith('/') ? settings.BaseUrl : settings.BaseUrl + "/");
            client.Timeout = TimeSpan.FromSeconds(20);
            client.DefaultRequestHeaders.UserAgent.ParseAdd(settings.UserAgent);
            client.DefaultRequestHeaders.AcceptLanguage.ParseAdd("es");
            client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        }).LogScrapes("openstreetmap");
    }
}
