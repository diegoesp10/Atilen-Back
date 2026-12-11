using Atilen.Application.Licensing;
using Atilen.Infrastructure.Alerts;
using Atilen.Infrastructure.Backups;
using Atilen.Infrastructure.Licensing;
using Atilen.Infrastructure.Persistence;
using Atilen.Infrastructure.RealData;
using Atilen.Infrastructure.Videos;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace Atilen.Infrastructure;

public static class DependencyInjection
{
    // La API: todo, con los trabajos en segundo plano (descargas, copias, renovaciones, avisos...).
    // Solo en el servicio de vídeo: sin la cuenta, el bucket y la clave de R2 no arranca (mejor eso que descubrirlo al subir
    // el primer vídeo).
    public static IServiceCollection AddVideoStorageCheck(this IServiceCollection services)
    {
        services.AddOptions<VideoStorageOptions>().ValidateOnStart();
        return services;
    }

    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddInfrastructureCore(configuration);
        services.AddBackgroundWork();

        // Copias de seguridad de las bases y los ficheros, su prueba semanal de restauración y su estado en /api/health.
        // Mal configuradas no arranca, y en Production son obligatorias (docs/copias-de-seguridad.md).
        services.AddBackups(configuration);

        // Solo en la API, la única que cobra licencias: con la pasarela mal configurada no arranca (mejor eso que descubrirlo
        // con el primer pago o con los avisos de Stripe rechazados), y en Production solo con Stripe en modo real.
        services.AddSingleton<IValidateOptions<LicensingOptions>, LicensingOptionsValidator>();
        services.AddOptions<LicensingOptions>().ValidateOnStart();

        return services;
    }

    // Lo que necesita cualquier proceso de la solución (la API y el servicio de vídeo): base de datos, identidad,
    // proveedores, almacenamiento y los servicios que usan los handlers; sin los trabajos en segundo plano, que
    // solo lanza la API (el servicio de vídeo tiene el suyo).
    public static IServiceCollection AddInfrastructureCore(this IServiceCollection services, IConfiguration configuration)
    {
        services.TryAddSingleton(TimeProvider.System);

        services.AddPersistence(configuration);
        services.AddIdentity(configuration);
        services.AddEmail(configuration);
        services.AddAdminAlerts(configuration);
        services.AddFootballData(configuration);
        services.AddOfficialSheets(configuration);
        services.AddVideos(configuration);
        services.AddGrounds(configuration);

        return services;
    }

    // Primero la base de datos reales (y, si está vacía y este entorno la crea, sus datos desde la base del entorno, antes
    // de que las migraciones del entorno quiten las tablas que ya solo viven en ella); después la del entorno.
    public static async Task MigrateDatabaseAsync(this IServiceProvider services, CancellationToken cancellationToken = default)
    {
        using var scope = services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<RealDataDbContext>().Database.MigrateAsync(cancellationToken);
        if (scope.ServiceProvider.GetRequiredService<IOptions<RealDataOptions>>().Value.SeedFromThisEnvironment)
            await scope.ServiceProvider.GetRequiredService<RealDataCopier>().SeedAsync(cancellationToken);

        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Database.MigrateAsync(cancellationToken);
    }
}
