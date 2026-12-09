using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Application.Grounds;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Grounds;
using Atilen.Domain.Matches;
using Atilen.Domain.Players;
using Atilen.Domain.Squads;
using Atilen.Domain.Teams;
using Atilen.Domain.Trainings;

namespace Atilen.Application.Trainings;

// El jugador abre la convocatoria: el cuerpo técnico pasa a ver el doble check.
public sealed record MarkCallUpSeenCommand(Guid CallUpId) : ICommand<MyCallUpDto>;

internal sealed class MarkCallUpSeenHandler(
    ICurrentUser currentUser, IPlayerStore players, ISquadStore squads, IMatchStore matches, ITeamStore teams, ICallUpStore callUps,
    IGroundStore grounds, IUnitOfWork unitOfWork, TimeProvider clock)
    : ICommandHandler<MarkCallUpSeenCommand, MyCallUpDto>
{
    public async Task<MyCallUpDto> Handle(MarkCallUpSeenCommand command, CancellationToken cancellationToken)
    {
        var player = await Resolvers.CurrentPlayerAsync(currentUser, players, cancellationToken);
        var callUp = await callUps.GetByIdAsync(command.CallUpId, cancellationToken)
            ?? throw new NotFoundException(ErrorCode.CallUpNotFound, command.CallUpId);
        var squad = await squads.GetByIdAsync(callUp.SquadId, cancellationToken)
            ?? throw new NotFoundException(ErrorCode.SquadNotFound, callUp.SquadId);
        var entry = squad.PlayerEntryOf(player.Id)
            ?? throw new ForbiddenException(ErrorCode.SquadPrivate);
        var match = await matches.GetByIdAsync(callUp.MatchId, cancellationToken)
            ?? throw new NotFoundException(ErrorCode.MatchNotFound, callUp.MatchId);

        var now = clock.GetUtcNow();
        var line = callUp.MarkSeen(entry.Id, now);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        var dto = await CallUps.MatchDtoAsync(match, teams, cancellationToken);
        var team = await teams.GetByIdAsync(squad.TeamId, cancellationToken);
        var ground = callUp.MeetGroundId is { } groundId ? await grounds.GetByIdAsync(groundId, cancellationToken) : null;
        return new MyCallUpDto(callUp.Id, squad.Id, team?.Name ?? "Tu equipo", dto, callUp.MeetAt, ground is null ? null : GroundDto.From(ground), callUp.MeetPlace,
            callUp.Notes, callUp.PublishedAt ?? now, match.KickoffAt <= now, TrainingMapper.ToDto(line, entry));
    }
}
