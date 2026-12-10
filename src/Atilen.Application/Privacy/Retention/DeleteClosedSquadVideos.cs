using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Abstractions.Videos;
using Atilen.Application.Common;
using Atilen.Domain.Common;
using Atilen.Domain.Privacy;
using Atilen.Domain.Videos;

namespace Atilen.Application.Privacy.Retention;

// La parte de los vídeos de PurgeClosedSquad. La lanza el servicio de vídeo, el único con la llave del almacén: los vídeos de
// las plantillas que llevan más de un año cerradas se eliminan como si los eliminara su club (la fila queda marcada, el
// compresor suelta el que tuviera entre manos y el archivo se borra) y las subidas a medias se descartan. La plantilla la
// borra después la API, cuando ya no le queda ninguno. Devuelve cuántos ha quitado: con Max, el resto en la próxima vuelta.
public sealed record DeleteClosedSquadVideosCommand(int Max) : ICommand<int>;

internal sealed class DeleteClosedSquadVideosHandler(
    IMatchVideoStore videos,
    IVideoUploadStore uploads,
    IVideoStorage storage,
    IVideoProcessingSignal processing,
    IUnitOfWork unitOfWork,
    TimeProvider clock) : ICommandHandler<DeleteClosedSquadVideosCommand, int>
{
    public async Task<int> Handle(DeleteClosedSquadVideosCommand command, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var cutoff = now - RetentionPeriods.ClosedClub;
        var max = Math.Max(1, command.Max);
        var expired = await videos.GetLiveOfSquadsClosedBeforeAsync(cutoff, max, cancellationToken);
        var pending = await uploads.GetOfSquadsClosedBeforeAsync(cutoff, max, cancellationToken);
        if (expired.Count == 0 && pending.Count == 0) return 0;

        foreach (var video in expired) video.Delete(now);
        foreach (var upload in pending) uploads.Remove(upload);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        // Ya están borrados para todos: si el almacén falla, el archivo queda como sobrante para la revisión del almacén.
        foreach (var video in expired)
        {
            processing.Cancel(video.Id);
            await StoredFiles.DeleteQuietlyAsync(storage.DeleteAsync, video.StorageKey);
        }
        foreach (var upload in pending) await StoredFiles.DeleteQuietlyAsync(storage.DiscardUploadAsync, upload.StorageKey);
        return expired.Count + pending.Count;
    }
}
