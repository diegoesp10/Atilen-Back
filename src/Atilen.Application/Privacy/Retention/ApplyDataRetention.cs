using Atilen.Application.Abstractions.Messaging;
using Atilen.Domain.Audit;
using Atilen.Domain.Privacy;

namespace Atilen.Application.Privacy.Retention;

// Lo que se borra de golpe al cumplir su plazo de conservación (política de privacidad, apartado 11; RetentionPeriods):
// - el registro de actividad caducado (2 años; lo de las bajas, 5);
// - lo que acredita cada baja, a los 5 años de cumplirse o cancelarse;
// - las elecciones de cookies, a los 2 años;
// - de un club cerrado hace más de un año, la taquilla, sus partidos y sus nombramientos (sus plantillas, una a una, en
//   PurgeClosedSquad);
// - compras, licencias, cobros y movimientos de cuentas borradas y clubes cerrados, a los 6 años;
// - las solicitudes de piloto, al año de su último cambio.
public sealed record ApplyDataRetentionCommand : ICommand<DataRetentionApplied>;

internal sealed class ApplyDataRetentionHandler(
    IAuditStore audit,
    IAccountDeletionStore deletions,
    ICookieStore cookies,
    IExpiredDataEraser eraser,
    Atilen.Domain.Pilot.IPilotRequestStore pilotRequests,
    TimeProvider clock) : ICommandHandler<ApplyDataRetentionCommand, DataRetentionApplied>
{
    public async Task<DataRetentionApplied> Handle(ApplyDataRetentionCommand command, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        return new DataRetentionApplied(
            AuditEntries: await audit.PurgeExpiredAsync(now, cancellationToken),
            DeletionProofs: await deletions.PurgeSettledBeforeAsync(now - RetentionPeriods.DeletionProof, cancellationToken),
            CookieConsents: await cookies.PurgeConsentsBeforeAsync(now - RetentionPeriods.CookieConsents, cancellationToken),
            ClosedClubRecords: await eraser.EraseClosedClubsAsync(now - RetentionPeriods.ClosedClub, cancellationToken),
            PaymentRecords: await eraser.ErasePaymentsAsync(now - RetentionPeriods.Payments, cancellationToken),
            PilotRequests: await pilotRequests.PurgeBeforeAsync(now - RetentionPeriods.PilotRequests, cancellationToken));
    }
}
