using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Moderation;
using FluentValidation;

namespace Atilen.Application.Reschedules;

public sealed record ProposeRescheduleCommand(Guid MatchId, Guid RescheduleId, DateTimeOffset KickoffAt, string? Message) : ICommand<MatchRescheduleViewDto>;

internal sealed class ProposeRescheduleValidator : AbstractValidator<ProposeRescheduleCommand>
{
    public ProposeRescheduleValidator(CommentModeration moderation)
    {
        RuleFor(x => x.RescheduleId).NotEmpty();
        RuleFor(x => x.KickoffAt).NotEmpty();
        RescheduleText.Rules(this, x => x.Message, "message", moderation);
    }
}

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
