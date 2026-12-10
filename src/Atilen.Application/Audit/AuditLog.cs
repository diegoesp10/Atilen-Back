using Atilen.Application.Abstractions.Identity;
using Atilen.Domain.Audit;
using Atilen.Domain.Clubs;
using Atilen.Domain.Coaches;
using Atilen.Domain.Players;

namespace Atilen.Application.Audit;

// El registro de actividad de los casos de uso. Lo anotado se guarda con el resto de cambios del caso de uso, en su
// SaveChangesAsync: si el cambio falla, no queda rastro de una acción que no ocurrió.
public interface IAuditLog
{
    // Con quien llama como autor: la cuenta, el administrador o, sin sesión (un trabajo programado), la plataforma.
    // Sin club indicado, el de la cuenta de club que llama.
    Task RecordAsync(AuditAction action, string summary, Guid? clubId = null, string? detail = null, CancellationToken cancellationToken = default);

    void Record(AuditAction action, AuditActor actor, string summary, Guid? clubId = null, string? detail = null);

    // La cuenta como autora aunque no haya sesión (la contraseña nueva con el enlace del correo); si es de club, con su club.
    Task RecordForAccountAsync(Guid userId, AuditAction action, string summary, CancellationToken cancellationToken = default);
}

internal sealed class AuditLog(
    ICurrentUser currentUser,
    IAuditStore store,
    IClubStore clubs,
    ICoachStore coaches,
    IPlayerStore players,
    TimeProvider clock) : IAuditLog
{
    public const string AdminName = "Administración";
    public const string PlatformName = "Atilen";

    public async Task RecordAsync(AuditAction action, string summary, Guid? clubId = null, string? detail = null, CancellationToken cancellationToken = default) =>
        Record(action, await CurrentActorAsync(cancellationToken), summary, clubId ?? currentUser.ClubId, detail);

    public void Record(AuditAction action, AuditActor actor, string summary, Guid? clubId = null, string? detail = null) =>
        store.Add(AuditEntry.Record(action, actor, summary, clubId, detail, clock.GetUtcNow()));

    public async Task RecordForAccountAsync(Guid userId, AuditAction action, string summary, CancellationToken cancellationToken = default)
    {
        if (await players.GetByUserIdAsync(userId, cancellationToken) is { } player)
            Record(action, new AuditActor(AuditActorKind.Player, userId, player.DisplayName), summary);
        else if (await coaches.GetByUserIdAsync(userId, cancellationToken) is { } coach)
            Record(action, new AuditActor(AuditActorKind.Coach, userId, coach.DisplayName), summary);
        else if (await clubs.GetByUserIdAsync(userId, cancellationToken) is { } club)
            Record(action, new AuditActor(AuditActorKind.Club, userId, club.Name), summary, club.Id);
        else
            Record(action, new AuditActor(AuditActorKind.System, userId, "Cuenta sin perfil"), summary);
    }

    private async Task<AuditActor> CurrentActorAsync(CancellationToken cancellationToken)
    {
        if (currentUser.IsAdmin)
            return new AuditActor(AuditActorKind.Admin, currentUser.UserId, AdminName);
        if (currentUser.ClubId is { } clubId)
            return new AuditActor(AuditActorKind.Club, currentUser.UserId, (await clubs.GetByIdAsync(clubId, cancellationToken))?.Name ?? "Club");
        if (currentUser.CoachId is { } coachId)
            return new AuditActor(AuditActorKind.Coach, currentUser.UserId, (await coaches.GetByIdAsync(coachId, cancellationToken))?.DisplayName ?? "Técnico");
        if (currentUser.PlayerId is { } playerId)
            return new AuditActor(AuditActorKind.Player, currentUser.UserId, (await players.GetByIdAsync(playerId, cancellationToken))?.DisplayName ?? "Jugador");
        return AuditActor.System(PlatformName);
    }
}
