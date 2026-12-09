using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Application.Moderation;
using Atilen.Domain.Common.Errors;
using FluentValidation;

namespace Atilen.Application.Reschedules;

public sealed record CancelRescheduleCommand(Guid MatchId, Guid RescheduleId, string? Message, bool Confirmed) : ICommand<MatchRescheduleViewDto>;

internal sealed class CancelRescheduleValidator : AbstractValidator<CancelRescheduleCommand>
{
    public CancelRescheduleValidator(CommentModeration moderation)
    {
        RuleFor(x => x.RescheduleId).NotEmpty();
        RuleFor(x => x.Confirmed).Equal(true).WithCatalogMessage(ErrorCode.RescheduleNotConfirmed);
        RescheduleText.Rules(this, x => x.Message, "message", moderation);
    }
}

internal sealed class CancelRescheduleHandler(RescheduleWork work) : ICommandHandler<CancelRescheduleCommand, MatchRescheduleViewDto>
{
    public async Task<MatchRescheduleViewDto> Handle(CancelRescheduleCommand command, CancellationToken cancellationToken)
    {
        var match = await work.MatchAsync(command.MatchId, cancellationToken);
        var actor = await work.Access.ActorAsync(match, null, cancellationToken);
        var reschedule = await work.RescheduleAsync(match, command.RescheduleId, cancellationToken);
        var entry = reschedule.Cancel(actor, command.Message, work.Now);
        return await work.CommitAsync(reschedule, match, entry, actor.TeamId, cancellationToken);
    }
}
