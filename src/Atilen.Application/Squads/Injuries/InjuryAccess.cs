using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Common;
using Atilen.Domain.Clubs;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Squads;
using FluentValidation;

namespace Atilen.Application.Squads.Injuries;

// Las lesiones las ve el cuerpo técnico y los jugadores vinculados a la plantilla, nunca el público.
internal static class InjuryAccess
{
    public static async Task<Squad> SquadForViewerAsync(ISquadStore squads, IClubStore clubs, ICurrentUser currentUser, Guid squadId, TimeProvider clock, CancellationToken cancellationToken)
    {
        var squad = await squads.GetByIdAsync(squadId, cancellationToken)
            ?? throw new NotFoundException(ErrorCode.SquadNotFound, squadId);

        if (!currentUser.IsAuthenticated)
            throw new UnauthenticatedException();

        if (!await SquadAccess.IsInsiderAsync(squad, currentUser, clock, clubs, cancellationToken))
            throw new ForbiddenException(ErrorCode.SquadPrivate);

        return squad;
    }

    public static async Task<PlayerInjury> InjuryOfAsync(Squad squad, Guid injuryId, IInjuryStore injuries, CancellationToken cancellationToken)
    {
        var injury = await injuries.GetByIdAsync(injuryId, cancellationToken);
        if (injury is null || injury.SquadId != squad.Id)
            throw new NotFoundException(ErrorCode.InjuryNotFound, injuryId);
        return injury;
    }

    // El parte y el alta son de días ya vividos: el contador de días de baja tiene que ser real. Lo que aún no ha pasado va
    // en la vuelta prevista.
    public static void EnsureNotFuture(DateOnly day, string errorCode, TimeProvider clock)
    {
        if (day > SquadAccess.Today(clock))
            throw new DomainException(errorCode);
    }

    // Las lesiones de quien causó baja son historial: se consultan y se pueden borrar (son datos de salud), pero no se
    // corrigen, ni se les da el alta o una recaída, ni se les suben pruebas.
    public static void EnsurePlayerInSquad(Squad squad, PlayerInjury injury)
    {
        if (squad.Players.FirstOrDefault(p => p.Id == injury.SquadPlayerId) is { IsActive: false } player)
            throw new DomainException(ErrorCode.SquadPlayerLeftReadOnly, player.FullName);
    }

    public static async Task<IReadOnlyList<InjuryDto>> ListAsync(
        Squad squad, IInjuryStore injuries, IInjuryDocumentStore documents, TimeProvider clock, CancellationToken cancellationToken)
    {
        var list = await injuries.GetBySquadAsync(squad.Id, cancellationToken);
        var attached = list.Count == 0 ? [] : await documents.GetByInjuryIdsAsync(list.Select(i => i.Id).ToList(), cancellationToken);
        return InjuryMapper.ToList(list, squad, SquadAccess.Today(clock), attached.ToLookup(d => d.InjuryId));
    }

    // Las pruebas e informes médicos los abren el club, el cuerpo técnico y el propio jugador. El administrador no: puede
    // revisar la plataforma en solo lectura, pero una radiografía no le hace falta para eso.
    public static async Task<bool> CanOpenDocumentsAsync(
        Squad squad, PlayerInjury injury, ICurrentUser currentUser, TimeProvider clock, IClubStore clubs, CancellationToken cancellationToken) =>
        await SquadAccess.IsManagerAsync(squad, currentUser, clock, clubs, cancellationToken)
        || (currentUser.PlayerId is { } playerId && squad.Players.Any(p => p.Id == injury.SquadPlayerId && p.PlayerId == playerId));

    // Son datos de salud, muchas veces de menores: el club, el cuerpo técnico y el administrador las ven todas; un jugador,
    // solo las suyas, nunca las de sus compañeros.
    public static async Task<Func<Guid, bool>> VisibleSquadPlayersAsync(Squad squad, ICurrentUser currentUser, TimeProvider clock, IClubStore clubs, CancellationToken cancellationToken)
    {
        if (currentUser.IsAdmin || await SquadAccess.IsManagerAsync(squad, currentUser, clock, clubs, cancellationToken))
            return _ => true;

        var own = squad.Players.Where(p => currentUser.PlayerId is { } playerId && p.PlayerId == playerId).Select(p => p.Id).ToHashSet();
        return own.Contains;
    }
}
