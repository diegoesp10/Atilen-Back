using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Reschedules;

namespace Atilen.Application.Reschedules;

public sealed record SendRescheduleCommand(Guid MatchId, Guid RescheduleId) : ICommand<MatchRescheduleViewDto>;

internal sealed class SendRescheduleHandler(RescheduleWork work) : ICommandHandler<SendRescheduleCommand, MatchRescheduleViewDto>
{
    public async Task<MatchRescheduleViewDto> Handle(SendRescheduleCommand command, CancellationToken cancellationToken)
    {
        var match = await work.MatchAsync(command.MatchId, cancellationToken);
        var actor = await work.Access.ActorAsync(match, null, cancellationToken);
        var reschedule = await work.RescheduleAsync(match, command.RescheduleId, cancellationToken);
        if (reschedule.Status != RescheduleStatus.Agreed) throw new ConflictException(ErrorCode.RescheduleNotAgreed);
        if (reschedule.FederationSentAt is not null) throw new ConflictException(ErrorCode.RescheduleAlreadySent);

        var mail = await work.Notices.PrepareFederationMailAsync(reschedule, match, cancellationToken)
            ?? throw new ConflictException(ErrorCode.RescheduleFederationUnavailable);
        var entry = reschedule.MarkSentToFederation(actor, mail.To, work.Now);
        return await work.CommitAsync(reschedule, match, entry, actor.TeamId, cancellationToken, mail);
    }
}
