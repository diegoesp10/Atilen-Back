using Atilen.Application.Abstractions.Messaging;
using Atilen.Domain.Common;
using Atilen.Domain.Matches;
using Atilen.Domain.Reschedules;

namespace Atilen.Application.Reschedules;

public sealed record RefreshReschedulesCommand : ICommand<ReschedulesRefreshed>;

public sealed record ReschedulesRefreshed(int Checked, int Applied, int Expired);

// El trabajo «match-reschedules»: pone al día con el calendario las solicitudes abiertas (aplicadas cuando la liga publica la
// hora acordada; caducadas si el partido empieza, se juega o se cancela) y avisa a los dos equipos.
internal sealed class RefreshReschedulesHandler(
    IMatchRescheduleStore reschedules, IMatchStore matches, RescheduleNotices notices, IUnitOfWork unitOfWork, TimeProvider clock)
    : ICommandHandler<RefreshReschedulesCommand, ReschedulesRefreshed>
{
    public async Task<ReschedulesRefreshed> Handle(RefreshReschedulesCommand command, CancellationToken cancellationToken)
    {
        var open = await reschedules.GetOpenAsync(cancellationToken);
        if (open.Count == 0) return new ReschedulesRefreshed(0, 0, 0);

        var now = clock.GetUtcNow();
        var matchMap = (await matches.GetByIdsAsync(open.Select(r => r.MatchId).Distinct(), cancellationToken)).ToDictionary(m => m.Id);
        int applied = 0, expired = 0;
        foreach (var reschedule in open)
        {
            if (!matchMap.TryGetValue(reschedule.MatchId, out var match)) continue;
            if (reschedule.Refresh(match, now) is not { } entry) continue;
            if (entry.Kind == RescheduleEntryKind.Applied) applied++;
            else expired++;
            await notices.RaiseAsync(reschedule, match, entry, cancellationToken);
        }

        if (applied + expired > 0) await unitOfWork.SaveChangesAsync(cancellationToken);
        return new ReschedulesRefreshed(open.Count, applied, expired);
    }
}
