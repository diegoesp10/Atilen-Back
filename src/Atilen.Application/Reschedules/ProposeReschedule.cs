using Atilen.Application.Abstractions.Messaging;

namespace Atilen.Application.Reschedules;

internal sealed class ProposeRescheduleHandler(RescheduleWork work) : ICommandHandler<ProposeRescheduleCommand, MatchRescheduleViewDto>
{
    public async Task<MatchRescheduleViewDto> Handle(ProposeRescheduleCommand command, CancellationToken cancellationToken)
    {
        var match = await work.MatchAsync(command.MatchId, cancellationToken);
        var actor = await work.Access.ActorAsync(match, null, cancellationToken);
        var reschedule = await work.RescheduleAsync(match, command.RescheduleId, cancellationToken);
        var entry = reschedule.Propose(match, actor, command.KickoffAt, command.Message, work.Now);
        return await work.CommitAsync(reschedule, match, entry, actor.TeamId, cancellationToken);
    }
}
