using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Application.Grounds;
using Atilen.Application.Squads.Suspensions;
using Atilen.Domain.Alerts;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Grounds;
using Atilen.Domain.Matches;
using Atilen.Domain.Players;
using Atilen.Domain.Squads;
using Atilen.Domain.Teams;
using Atilen.Domain.Trainings;
using FluentValidation;

namespace Atilen.Application.Trainings;

// El jugador firma la convocatoria: Confirmed si va convocado, Acknowledged si no. Sin notas ni «no puedo»: lo que
// cambie se habla con el cuerpo técnico, que es quien emite la convocatoria.
public sealed record RespondCallUpCommand(Guid CallUpId, CallUpResponse Response) : ICommand<MyCallUpDto>;

internal sealed class RespondCallUpValidator : AbstractValidator<RespondCallUpCommand>
{
    public RespondCallUpValidator()
    {
        RuleFor(x => x.CallUpId).NotEmpty();
        RuleFor(x => x.Response).IsInEnum();
    }
}

internal sealed class RespondCallUpHandler(
    ICurrentUser currentUser, IPlayerStore players, ISquadStore squads, IMatchStore matches, ITeamStore teams, ICallUpStore callUps,
    IGroundStore grounds, IAlertStore alerts, IUnitOfWork unitOfWork, IInjuryStore injuries, SuspensionReader suspensions, TimeProvider clock)
    : ICommandHandler<RespondCallUpCommand, MyCallUpDto>
{
    public async Task<MyCallUpDto> Handle(RespondCallUpCommand command, CancellationToken cancellationToken)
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
        var line = callUp.Respond(entry.Id, command.Response, match, now);
        var dto = await CallUps.MatchDtoAsync(match, teams, cancellationToken);

        // Firmada: el aviso de la convocatoria que tenía el jugador se da por resuelto. Al cuerpo técnico no le llega
        // nada: la firma se ve en la propia convocatoria.
        foreach (var alert in await alerts.GetForAsync(null, player.Id, null, cancellationToken))
            if (alert.Key.StartsWith(CallUps.PlayerKeyPrefix(callUp.Id, line.Id), StringComparison.Ordinal)) alert.Resolve(now);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        var team = await teams.GetByIdAsync(squad.TeamId, cancellationToken);
        var ground = callUp.MeetGroundId is { } groundId ? await grounds.GetByIdAsync(groundId, cancellationToken) : null;
        var own = await CallUps.OwnInjuriesAsync(squad, entry, injuries, SquadAccess.Today(clock), cancellationToken);
        var sanctions = await suspensions.LoadAsync(squad, cancellationToken);
        return new MyCallUpDto(callUp.Id, squad.Id, team?.Name ?? "Tu equipo", dto, callUp.MeetAt, ground is null ? null : GroundDto.From(ground), callUp.MeetPlace,
            callUp.Notes, callUp.PublishedAt ?? now, match.KickoffAt <= now,
            TrainingMapper.WithSuspension(TrainingMapper.WithInjury(TrainingMapper.ToDto(line, entry), match.KickoffAt, match.Id, own), match.Id, sanctions));
    }
}
