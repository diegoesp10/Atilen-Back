using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Reschedules;
using FluentValidation;

namespace Atilen.Application.Reschedules;

public sealed record AcceptRescheduleCommand(Guid MatchId, Guid RescheduleId, Guid ProposalId, bool Confirmed) : ICommand<MatchRescheduleViewDto>;

internal sealed class AcceptRescheduleValidator : AbstractValidator<AcceptRescheduleCommand>
{
    public AcceptRescheduleValidator()
    {
        RuleFor(x => x.RescheduleId).NotEmpty();
        RuleFor(x => x.ProposalId).NotEmpty();
        RuleFor(x => x.Confirmed).Equal(true).WithCatalogMessage(ErrorCode.RescheduleNotConfirmed);
    }
}

internal sealed class AcceptRescheduleHandler(RescheduleWork work) : ICommandHandler<AcceptRescheduleCommand, MatchRescheduleViewDto>
{
    public async Task<MatchRescheduleViewDto> Handle(AcceptRescheduleCommand command, CancellationToken cancellationToken)
    {
        var match = await work.MatchAsync(command.MatchId, cancellationToken);
        var actor = await work.Access.ActorAsync(match, null, cancellationToken);
        var reschedule = await work.RescheduleAsync(match, command.RescheduleId, cancellationToken);
        // Si entretanto llegó otra propuesta (o un cambio de la misma), no se acepta a ciegas: que la revise.
        if (reschedule.Status == RescheduleStatus.Negotiating && reschedule.CurrentProposal?.Id != command.ProposalId)
            throw new ConflictException(ErrorCode.RescheduleProposalChanged);

        var accepted = reschedule.Accept(actor, command.ProposalId, work.Now);
        var mail = await work.MarkSentIfPossibleAsync(reschedule, match, actor, cancellationToken);
        return await work.CommitAsync(reschedule, match, accepted, actor.TeamId, cancellationToken, mail);
    }
}
