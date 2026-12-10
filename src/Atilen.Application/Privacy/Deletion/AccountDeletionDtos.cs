using System.ComponentModel;

namespace Atilen.Application.Privacy.Deletion;

public sealed record AccountDeletionDto(
    [property: Description("Cuándo se borrará la cuenta si no se cancela la baja (30 días después de pedirla).")]
    DateTimeOffset DueAt);

// Lo que se borra de golpe al cumplirse la baja: tablas de la propia persona (lesiones, seguimientos, biblioteca, jugadas,
// avisos, visionados, sesiones...), sin reglas de agregado que comprobar. Va en la misma transacción que los cambios
// pendientes del caso de uso (el perfil anonimizado, las fichas desvinculadas, la cuenta borrada): o queda todo o nada.
public interface IPersonalDataEraser
{
    Task<ErasedFiles> EraseAndSaveAsync(ErasureTarget target, CancellationToken cancellationToken);
}

// SquadPlayerIds: las fichas que tuvo el jugador en las plantillas, para borrar sus lesiones (lo demás de la ficha es del
// club y se queda). CoachName: el nombre que tenía el técnico, para cambiarlo por «Técnico dado de baja» en las jugadas que
// mandó a sus jugadores.
public sealed record ErasureTarget(
    Guid UserId, Guid? PlayerId, Guid? CoachId, IReadOnlyCollection<Guid> SquadPlayerIds, string? CoachName = null, Guid? ClubId = null);

// Las claves de los ficheros que quedan sin dueño en sus almacenes, para borrarlos después de guardar.
public sealed record ErasedFiles(IReadOnlyList<string> InjuryDocuments, IReadOnlyList<string> QualificationDocuments);
