using Atilen.Application.Abstractions.Messaging;

namespace Atilen.Application.Reschedules;

public sealed record MarkReschedulePresentedCommand(Guid MatchId, Guid RescheduleId) : ICommand<MatchRescheduleViewDto>;

internal sealed class MarkReschedulePresentedHandler(RescheduleWork work) : ICommandHandler<MarkReschedulePresentedCommand, MatchRescheduleViewDto>
{
    public async Task<MatchRescheduleViewDto> Handle(MarkReschedulePresentedCommand command, CancellationToken cancellationToken)
    {
        var match = await work.MatchAsync(command.MatchId, cancellationToken);
        var actor = await work.Access.ActorAsync(match, null, cancellationToken);
        var reschedule = await work.RescheduleAsync(match, command.RescheduleId, cancellationToken);
        var entry = reschedule.MarkPresented(actor, work.Now);
        return await work.CommitAsync(reschedule, match, entry, actor.TeamId, cancellationToken);
    }
}
