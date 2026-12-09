using Atilen.Api.Infrastructure;
using Atilen.Hosting;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Atilen.Api.Extensions;

public static class ApiServiceExtensions
{
    public static IServiceCollection AddApi(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddWebHost(configuration);
        services.Replace(ServiceDescriptor.Scoped<Atilen.Application.Seasons.ISeasonRequest, SeasonRequest>());
        services.AddOpenApiDocs(configuration, ApiDocs.Info);
        services.AddPasswordResetRateLimits();

        return services;
    }
}
