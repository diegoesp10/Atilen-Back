using Atilen.Application.Abstractions.Coaches;
using Atilen.Application.Abstractions.Email;
using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Medical;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Abstractions.Teams;
using Atilen.Application.Audit;
using Atilen.Application.Common;
using Atilen.Domain.Audit;
using Atilen.Domain.Clubs;
using Atilen.Domain.Coaches;
using Atilen.Domain.Players;
using Atilen.Domain.Privacy;
using Atilen.Domain.Squads;

namespace Atilen.Application.Privacy.Deletion;

// Cumplir una baja cuando pasan sus 30 días (lo lanza el trabajo de los plazos, una baja cada vez). La persona se borra:
// - Jugador: sus fichas en las plantillas quedan «De baja» y sin enlace a la cuenta (son la historia del club); sus
//   lesiones y documentos médicos se borran.
// - Técnico: sale de los cuerpos técnicos y sus nombramientos vigentes se revocan; lo que anotó en las plantillas sigue, a
//   nombre de «Técnico dado de baja».
// - Club: se cierra (ClubClosure).
// De los dos primeros se borran además el perfil, la foto, los títulos, los seguimientos, la biblioteca, las jugadas, los
// avisos y las sesiones, y la cuenta de Identity (el email queda libre). Lo que la ley obliga a guardar (compras de pases,
// la licencia y sus pagos) queda bloqueado en la fila anónima del perfil hasta que se cumple su plazo.
public sealed record CompleteAccountDeletionCommand(Guid DeletionId) : ICommand<bool>;

internal sealed class CompleteAccountDeletionHandler(
    IAccountDeletionStore deletions,
    IIdentityService identity,
    IPlayerStore players,
    ICoachStore coaches,
    ISquadStore squads,
    ICoachAppointmentStore appointments,
    ClubClosure clubClosure,
    IPersonalDataEraser eraser,
    IPlayerPhotoStorage photos,
    IInjuryDocumentStorage injuryDocuments,
    IQualificationDocumentStorage qualificationDocuments,
    IEmailOutbox outbox,
    IAuditLog audit,
    TimeProvider clock) : ICommandHandler<CompleteAccountDeletionCommand, bool>
{
    public async Task<bool> Handle(CompleteAccountDeletionCommand command, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var deletion = await deletions.GetByIdAsync(command.DeletionId, cancellationToken);
        if (deletion is null || !deletion.IsDue(now)) return false;

        var (target, photoKey, kind) = deletion switch
        {
            { PlayerId: { } playerId } => await ForgetPlayerAsync(deletion.UserId, playerId, now, cancellationToken),
            { CoachId: { } coachId } => await ForgetCoachAsync(deletion.UserId, coachId, now, cancellationToken),
            { ClubId: { } clubId } => (await clubClosure.CloseAsync(deletion.UserId, clubId, now, cancellationToken), null, "club"),
            _ => throw new InvalidOperationException($"La baja {deletion.Id} no tiene perfil."),
        };

        var email = await identity.ForgetUserAsync(deletion.UserId, cancellationToken);
        deletion.Complete(now);
        audit.Record(AuditAction.AccountDeleted, AuditActor.System(AuditLog.PlatformName),
            $"Cuenta de {kind} borrada al cumplirse la baja pedida el {AccountDeletionEmails.Day(deletion.RequestedAt)}",
            deletion.ClubId, $"Baja {deletion.Id}");
        var files = await eraser.EraseAndSaveAsync(target, cancellationToken);

        // Ya está borrado en la base: lo que sigue no se deshace si falla (los ficheros sobrantes los encuentra la revisión
        // del almacén).
        if (email is not null) outbox.Enqueue(AccountDeletionEmails.Completed(email));
        await StoredFiles.DeleteQuietlyAsync(photos.DeleteAsync, photoKey);
        foreach (var key in files.InjuryDocuments) await StoredFiles.DeleteQuietlyAsync(injuryDocuments.DeleteAsync, key);
        foreach (var key in files.QualificationDocuments) await StoredFiles.DeleteQuietlyAsync(qualificationDocuments.DeleteAsync, key);
        return true;
    }

    private async Task<(ErasureTarget, string?, string)> ForgetPlayerAsync(Guid userId, Guid playerId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var squadPlayerIds = new List<Guid>();
        foreach (var squad in await squads.GetAllByPlayerAsync(playerId, cancellationToken))
            squadPlayerIds.AddRange(squad.ForgetPlayer(playerId, now).Select(p => p.Id));

        var player = await players.GetByIdAsync(playerId, cancellationToken);
        var photoKey = player?.PhotoKey;
        player?.Forget(now);
        return (new ErasureTarget(userId, playerId, null, squadPlayerIds), photoKey, "jugador");
    }

    private async Task<(ErasureTarget, string?, string)> ForgetCoachAsync(Guid userId, Guid coachId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        foreach (var squad in await squads.GetAllByCoachAsync(coachId, cancellationToken))
            squad.ForgetStaff(coachId, now);

        var today = SquadAccess.Today(clock);
        foreach (var appointment in await appointments.GetByCoachAsync(coachId, cancellationToken))
        {
            if (!appointment.IsRevoked && appointment.ValidUntil >= today) appointment.Revoke(now);
        }

        var coach = await coaches.GetByIdAsync(coachId, cancellationToken);
        var name = coach?.DisplayName;
        var photoKey = coach?.PhotoKey;
        coach?.Forget(now);
        return (new ErasureTarget(userId, null, coachId, [], name), photoKey, "técnico");
    }
}
