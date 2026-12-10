using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Privacy.Retention;

namespace Atilen.Videos.Workers;

// La parte de los vídeos del plazo de los clubes cerrados (DeleteClosedSquadVideos): este proceso es el único con la llave
// del almacén. Al arrancar y cada pocas horas elimina los vídeos y descarta las subidas de las plantillas que llevan más de
// un año cerradas; la API borra después cada plantilla en su trabajo de los plazos, cuando ya no le queda ninguno.
internal sealed class ClosedSquadVideosWorker(IServiceScopeFactory scopes, ILogger<ClosedSquadVideosWorker> logger) : BackgroundService
{
    private static readonly TimeSpan StartDelay = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan Every = TimeSpan.FromHours(6);

    // Los de una vuelta caben de sobra; si alguna vez hay más, siguen en la siguiente tanda de la misma vuelta.
    private const int PerBatch = 50;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Que la API haya aplicado las migraciones antes de mirar la base.
        await Task.Delay(StartDelay, stoppingToken);
        using var timer = new PeriodicTimer(Every);
        do
        {
            try
            {
                var deleted = 0;
                int batch;
                do
                {
                    using var scope = scopes.CreateScope();
                    var handler = scope.ServiceProvider.GetRequiredService<ICommandHandler<DeleteClosedSquadVideosCommand, int>>();
                    batch = await handler.Handle(new DeleteClosedSquadVideosCommand(PerBatch), stoppingToken);
                    deleted += batch;
                }
                while (batch > 0 && !stoppingToken.IsCancellationRequested);

                if (deleted > 0)
                    logger.LogInformation("Vídeos y subidas de plantillas cerradas hace más de un año, borrados: {Deleted}", deleted);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "No se pudieron borrar los vídeos de las plantillas cerradas; se vuelve a intentar en {Hours} h", Every.TotalHours);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
