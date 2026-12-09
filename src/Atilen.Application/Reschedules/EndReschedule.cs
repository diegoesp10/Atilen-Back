using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Moderation;
using FluentValidation;

namespace Atilen.Application.Reschedules;

public sealed record EndRescheduleCommand(Guid MatchId, Guid RescheduleId, string? Message) : ICommand<MatchRescheduleViewDto>;

internal sealed class EndRescheduleValidator : AbstractValidator<EndRescheduleCommand>
{
    public EndRescheduleValidator(CommentModeration moderation)
    {
        RuleFor(x => x.RescheduleId).NotEmpty();
        RescheduleText.Rules(this, x => x.Message, "message", moderation);
    }
}

internal sealed class EndRescheduleHandler(RescheduleWork work) : ICommandHandler<EndRescheduleCommand, MatchRescheduleViewDto>
{
    public async Task<MatchRescheduleViewDto> Handle(EndRescheduleCommand command, CancellationToken cancellationToken)
    {
        var match = await work.MatchAsync(command.MatchId, cancellationToken);
        var actor = await work.Access.ActorAsync(match, null, cancellationToken);
        var reschedule = await work.RescheduleAsync(match, command.RescheduleId, cancellationToken);
        var entry = reschedule.End(actor, command.Message, work.Now);
        return await work.CommitAsync(reschedule, match, entry, actor.TeamId, cancellationToken);
    }
}
