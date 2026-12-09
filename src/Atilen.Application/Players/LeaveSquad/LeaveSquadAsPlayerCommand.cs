using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Application.Highlights;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Players;
using Atilen.Domain.Squads;

namespace Atilen.Application.Players.LeaveSquad;

public sealed record LeaveSquadAsPlayerCommand : ICommand<PlayerDto>;

// El jugador se desvincula de su ficha. Si no sigue en otro equipo del club, las jugadas destacadas que le cubría el club
// pasan a su cuenta.
internal sealed class LeaveSquadAsPlayerHandler(
    ICurrentUser currentUser,
    IPlayerStore players,
    ISquadStore squads,
    HighlightCoverRelease highlights,
    IUnitOfWork unitOfWork,
    TimeProvider clock) : ICommandHandler<LeaveSquadAsPlayerCommand, PlayerDto>
{
    public async Task<PlayerDto> Handle(LeaveSquadAsPlayerCommand command, CancellationToken cancellationToken)
    {
        var player = await Resolvers.CurrentPlayerAsync(currentUser, players, cancellationToken);

        var squad = await squads.GetByPlayerAsync(player.Id, cancellationToken)
            ?? throw new ConflictException(ErrorCode.PlayerNotInSquad);

        squad.UnlinkPlayer(player.Id);
        await highlights.ReleaseAsync(squad, player.Id, clock.GetUtcNow(), cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return PlayerMapper.ToDto(player, null, null, null, null);
    }
}
