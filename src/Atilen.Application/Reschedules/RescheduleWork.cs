using Atilen.Application.Common;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Matches;
using Atilen.Domain.Reschedules;
using Microsoft.Extensions.Logging;

namespace Atilen.Application.Reschedules;

// Lo común de las órdenes sobre una solicitud: el partido, la solicitud al día con el calendario y guardar avisando.
internal sealed class RescheduleWork(
    IMatchStore matches, IMatchRescheduleStore reschedules, RescheduleAccess access, RescheduleView view, RescheduleNotices notices,
    IUnitOfWork unitOfWork, TimeProvider clock, ILogger<RescheduleWork> logger)
{
    public RescheduleAccess Access => access;
    public RescheduleNotices Notices => notices;
    public DateTimeOffset Now => clock.GetUtcNow();

    public async Task<Match> MatchAsync(Guid matchId, CancellationToken cancellationToken) =>
        await matches.GetByIdAsync(matchId, cancellationToken) ?? throw new NotFoundException(ErrorCode.MatchNotFound, matchId);

    // La solicitud de ese partido, puesta al día con el calendario. Si justo ahora ha caducado o se ha aplicado, se guarda
    // (con sus avisos) y la orden no sigue: 409 reschedule.closed.
    public async Task<MatchReschedule> RescheduleAsync(Match match, Guid rescheduleId, CancellationToken cancellationToken)
    {
        var reschedule = await reschedules.GetByIdAsync(rescheduleId, cancellationToken);
        if (reschedule is null || reschedule.MatchId != match.Id) throw new NotFoundException(ErrorCode.RescheduleNotFound);
        if (reschedule.Refresh(match, Now) is { } closed)
        {
            await notices.RaiseAsync(reschedule, match, closed, cancellationToken);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            throw new ConflictException(ErrorCode.RescheduleClosed);
        }
        return reschedule;
    }

    public async Task<MatchRescheduleViewDto> CommitAsync(
        MatchReschedule reschedule, Match match, RescheduleEntry entry, Guid teamId, CancellationToken cancellationToken, FederationMail? mail = null)
    {
        await notices.RaiseAsync(reschedule, match, entry, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        if (mail is not null && !notices.Dispatch(mail))
            logger.LogError("El acuerdo de cambio de horario {Reschedule} quedó como enviado a {To}, pero la cola de correo no lo ha admitido", reschedule.Id, mail.To);
        return await view.BuildAsync(match, teamId, cancellationToken);
    }

    // Con acuerdo y la federación con correo, el acuerdo sale ya: se apunta el envío antes de guardar y el correo se encola
    // después, con lo guardado.
    public async Task<FederationMail?> MarkSentIfPossibleAsync(MatchReschedule reschedule, Match match, RescheduleActor actor, CancellationToken cancellationToken)
    {
        if (await notices.PrepareFederationMailAsync(reschedule, match, cancellationToken) is not { } mail) return null;
        reschedule.MarkSentToFederation(actor, mail.To, Now);
        return mail;
    }
}
