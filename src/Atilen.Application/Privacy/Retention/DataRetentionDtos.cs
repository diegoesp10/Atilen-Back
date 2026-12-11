namespace Atilen.Application.Privacy.Retention;

// Lo que el trabajo de los plazos borra directamente en la base, sin cargar las entidades: son tablas enteras de lo que ya
// no ve nadie y pueden ser muchas filas. Cada método va en su propia transacción.
public interface IExpiredDataEraser
{
    // De los clubes cerrados antes de la fecha, lo que no cuelga de sus plantillas: la taquilla, los partidos que añadieron
    // y los nombramientos que ya no usa ningún cuerpo técnico.
    Task<int> EraseClosedClubsAsync(DateTimeOffset closedBefore, CancellationToken cancellationToken);

    // Compras, licencias, cobros y movimientos del saldo de las cuentas borradas y los clubes cerrados, pasado su plazo.
    Task<int> ErasePaymentsAsync(DateTimeOffset before, CancellationToken cancellationToken);
}

// Una plantilla cerrada, de golpe y en una transacción. Devuelve null, sin borrar nada, si ya no está cerrada desde antes
// de la fecha (el club ha vuelto a por ella) o si aún le quedan vídeos sin borrar o subidas a medias (sus archivos los
// borra antes el servicio de vídeo: DeleteClosedSquadVideos).
public interface IClosedSquadEraser
{
    Task<ClosedSquadFiles?> EraseAsync(Guid squadId, DateTimeOffset closedBefore, CancellationToken cancellationToken);
}

// Los ficheros que quedan sin dueño en sus almacenes, para borrarlos después de guardar.
public sealed record ClosedSquadFiles(IReadOnlyList<string> InjuryDocuments);

// Lo que ha borrado una pasada, en filas.
public sealed record DataRetentionApplied(
    int AuditEntries,
    int DeletionProofs,
    int CookieConsents,
    int ClosedClubRecords,
    int PaymentRecords,
    int PilotRequests);
