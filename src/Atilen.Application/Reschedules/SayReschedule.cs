using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Moderation;
using FluentValidation;

namespace Atilen.Application.Reschedules;

public sealed record SayRescheduleCommand(Guid MatchId, Guid RescheduleId, string Text) : ICommand<MatchRescheduleViewDto>;

internal sealed class SayRescheduleValidator : AbstractValidator<SayRescheduleCommand>
{
    public SayRescheduleValidator(CommentModeration moderation)
    {
        RuleFor(x => x.RescheduleId).NotEmpty();
        RuleFor(x => x.Text).NotEmpty().WithName("text");
        RescheduleText.Rules(this, x => x.Text, "text", moderation);
    }
}

internal sealed class SayRescheduleHandler(RescheduleWork work) : ICommandHandler<SayRescheduleCommand, MatchRescheduleViewDto>
{
    public async Task<MatchRescheduleViewDto> Handle(SayRescheduleCommand command, CancellationToken cancellationToken)
    {
        var match = await work.MatchAsync(command.MatchId, cancellationToken);
        var actor = await work.Access.ActorAsync(match, null, cancellationToken);
        var reschedule = await work.RescheduleAsync(match, command.RescheduleId, cancellationToken);
        var entry = reschedule.Say(actor, command.Text, work.Now);
        return await work.CommitAsync(reschedule, match, entry, actor.TeamId, cancellationToken);
    }
}
