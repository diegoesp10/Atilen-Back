using Atilen.Application.Abstractions.Alerts;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Admin.Alerts;
using Atilen.Infrastructure.Persistence;
using Atilen.Infrastructure.RealData;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Atilen.Infrastructure.Alerts;

// Los avisos al administrador: el primero de cada clave sale en el momento y, mientras siga pasando, uno al día como
// mucho. Lo avisado se apunta en la base del entorno (también dentro de una descarga de datos reales).
internal sealed class AdminAlerts(
    IServiceScopeFactory scopes, IOptions<AdminAlertOptions> options, TimeProvider clock, ILogger<AdminAlerts> logger) : IAdminAlerts
{
    public static readonly TimeSpan Silence = TimeSpan.FromHours(24);

    public async Task RaiseAsync(AdminAlert alert, CancellationToken cancellationToken)
    {
        var to = options.Value.Email;
        if (string.IsNullOrWhiteSpace(to)) return;
        try
        {
            using var scope = scopes.CreateEnvironmentScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var now = clock.GetUtcNow();
            // Pasado el silencio, lo apuntado ya no frena nada: se borra y la tabla se queda con lo de las últimas 24 horas.
            await db.Set<AdminAlertState>().Where(s => s.LastSentAt <= now - Silence).ExecuteDeleteAsync(cancellationToken);
            var state = await db.Set<AdminAlertState>().SingleOrDefaultAsync(s => s.Key == alert.Key, cancellationToken);
            if (state is not null) return;

            var handler = scope.ServiceProvider.GetRequiredService<ICommandHandler<SendAdminAlertCommand, bool>>();
            if (!await handler.Handle(new SendAdminAlertCommand(to, alert, now), cancellationToken))
            {
                logger.LogWarning("No se ha podido avisar por correo al administrador ({Key}): el correo no está configurado o la cola está llena", alert.Key);
                return;
            }

            db.Add(new AdminAlertState { Key = alert.Key, LastSentAt = now });
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "No se ha podido avisar al administrador ({Key})", alert.Key);
        }
    }

    public async Task ResolveAsync(string key, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(options.Value.Email)) return;
        try
        {
            using var scope = scopes.CreateEnvironmentScope();
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().Set<AdminAlertState>()
                .Where(s => s.Key == key).ExecuteDeleteAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "No se ha podido rearmar el aviso al administrador {Key}", key);
        }
    }
}
