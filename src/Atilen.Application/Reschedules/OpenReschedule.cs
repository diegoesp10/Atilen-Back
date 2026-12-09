using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Reschedules;
using Atilen.Domain.Teams;

namespace Atilen.Application.Reschedules;

internal sealed class OpenRescheduleHandler(RescheduleWork work, IMatchRescheduleStore reschedules, IUnitOfWork unitOfWork, ITeamStore teams)
    : ICommandHandler<OpenRescheduleCommand, MatchRescheduleViewDto>
{
    public async Task<MatchRescheduleViewDto> Handle(OpenRescheduleCommand command, CancellationToken cancellationToken)
    {
        var match = await work.MatchAsync(command.MatchId, cancellationToken);
        var actor = await work.Access.ActorAsync(match, null, cancellationToken);
        var now = work.Now;

        // Antes de abrir otra: las abiertas, al día con el calendario (una que acaba de caducar ya no estorba).
        var refreshed = false;
        foreach (var existing in (await reschedules.GetByMatchAsync(match.Id, cancellationToken)).Where(r => r.IsOpen))
        {
            if (existing.Refresh(match, now) is { } closed)
            {
                await work.Notices.RaiseAsync(existing, match, closed, cancellationToken);
                refreshed = true;
            }
            else
            {
                if (refreshed) await unitOfWork.SaveChangesAsync(cancellationToken);
                throw new ConflictException(ErrorCode.RescheduleAlreadyOpen);
            }
        }

        if (!MatchReschedule.CanBeRequested(match, now))
        {
            if (refreshed) await unitOfWork.SaveChangesAsync(cancellationToken);
            throw new ConflictException(ErrorCode.RescheduleMatchNotUpcoming);
        }
        var other = match.OpponentOf(actor.TeamId);
        if (!await work.Access.IsLicensedAsync(other, cancellationToken))
        {
            if (refreshed) await unitOfWork.SaveChangesAsync(cancellationToken);
            throw new ConflictException(ErrorCode.RescheduleOtherTeamUnavailable, (await teams.GetByIdAsync(other, cancellationToken))?.Name ?? "El otro equipo");
        }

        var reschedule = MatchReschedule.Open(match, actor, command.KickoffAt, command.Message, now);
        reschedules.Add(reschedule);
        return await work.CommitAsync(reschedule, match, reschedule.Entries.Single(), actor.TeamId, cancellationToken);
    }
}
