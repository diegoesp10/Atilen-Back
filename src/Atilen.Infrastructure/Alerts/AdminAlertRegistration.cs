using Atilen.Application.Abstractions.Alerts;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Atilen.Infrastructure.Alerts;

internal static class AdminAlertRegistration
{
    // Con la dirección mal escrita no arranca (mejor eso que no enterarse de un fallo).
    public static IServiceCollection AddAdminAlerts(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton<IValidateOptions<AdminAlertOptions>, AdminAlertOptionsValidator>();
        services.AddOptions<AdminAlertOptions>().Bind(configuration.GetSection(AdminAlertOptions.SectionName)).ValidateOnStart();
        services.AddSingleton<IAdminAlerts, AdminAlerts>();
        return services;
    }
}
