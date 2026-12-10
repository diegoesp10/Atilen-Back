using Atilen.Application.Abstractions.Medical;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Domain.Privacy;

namespace Atilen.Application.Privacy.Retention;

// Borrar una plantilla que lleva más de un año cerrada (lo lanza el trabajo de los plazos, una cada vez): su club se dio de
// baja y no ha vuelto a por ella. Se va con todo lo suyo: fichas, cuerpo técnico, actas, estadísticas, entrenamientos,
// convocatorias, lesiones con sus documentos, vídeos con su análisis y pases. Los archivos de los vídeos los borra antes el
// servicio de vídeo (DeleteClosedSquadVideos): hasta entonces la plantilla espera. Las compras y los cobros no cuelgan de
// ella y siguen su propio plazo (6 años), y las jugadas que guardaron sus jugadores y técnicos son de ellos y se quedan.
public sealed record PurgeClosedSquadCommand(Guid SquadId) : ICommand<bool>;

internal sealed class PurgeClosedSquadHandler(
    IClosedSquadEraser eraser,
    IInjuryDocumentStorage injuryDocuments,
    TimeProvider clock) : ICommandHandler<PurgeClosedSquadCommand, bool>
{
    public async Task<bool> Handle(PurgeClosedSquadCommand command, CancellationToken cancellationToken)
    {
        var files = await eraser.EraseAsync(command.SquadId, clock.GetUtcNow() - RetentionPeriods.ClosedClub, cancellationToken);
        if (files is null) return false;

        // Ya está borrada en la base: lo que sigue no se deshace si falla (los ficheros sobrantes los encuentra la revisión
        // del almacén).
        foreach (var key in files.InjuryDocuments) await StoredFiles.DeleteQuietlyAsync(injuryDocuments.DeleteAsync, key);
        return true;
    }
}
