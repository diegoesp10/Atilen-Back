using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

namespace Atilen.Infrastructure.Backups;

public static class BackupRegistration
{
    // Lo que usan las copias, en la API (sus trabajos) y en la línea de órdenes (BackupCommandLine).
    public static IServiceCollection AddBackupTools(this IServiceCollection services, IConfiguration configuration)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<IValidateOptions<BackupOptions>, BackupOptionsValidator>();
        services.AddOptions<BackupOptions>().Bind(configuration.GetSection(BackupOptions.SectionName)).ValidateOnStart();
        services.TryAddSingleton<BackupTargets>();
        services.TryAddSingleton<BackupGate>();
        services.TryAddSingleton<IBackupStore>(sp =>
        {
            var store = sp.GetRequiredService<IOptions<BackupOptions>>().Value.Store;
            return store.Provider == BackupOptions.R2Store ? new R2BackupStore(store.R2) : new FolderBackupStore(store.Folder);
        });
        services.TryAddSingleton<BackupRunner>();
        services.TryAddSingleton<BackupRestorer>();
        return services;
    }

    // Solo en la API: los dos trabajos (la copia y su prueba semanal) y el estado en /api/health (el aviso por correo de un
    // fallo es el de todos los trabajos: Alerts:Email).
    internal static IServiceCollection AddBackups(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddBackupTools(configuration);
        services.AddHostedService<BackupWorker>();
        services.AddHostedService<BackupRestoreTestWorker>();
        if (configuration.GetValue<bool>($"{BackupOptions.SectionName}:Enabled"))
            services.AddHealthChecks().AddCheck<BackupHealthCheck>("backup", HealthStatus.Degraded);
        return services;
    }
}
