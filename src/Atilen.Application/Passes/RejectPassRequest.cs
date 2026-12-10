using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Audit;
using Atilen.Domain.Alerts;
using Atilen.Domain.Audit;
using Atilen.Domain.Clubs;
using Atilen.Domain.Coaches;
using Atilen.Domain.Common;
using Atilen.Domain.Matches;
using Atilen.Domain.Passes;
using Atilen.Domain.Players;
using Atilen.Domain.Teams;
using Atilen.Domain.Videos;
using Microsoft.Extensions.Options;

namespace Atilen.Application.Passes;

public sealed record RejectPassRequestCommand(Guid RequestId) : ICommand<ClubPassRequestDto>;

internal sealed class RejectPassRequestHandler(
    ICurrentUser currentUser,
    IClubStore clubs,
    IPlayerStore players,
    ICoachStore coaches,
    IMatchPassRequestStore requests,
    IMatchStore matches,
    ITeamStore teams,
    IMatchVideoStore videos,
    IMatchPassStore passes,
    IMatchPassPriceStore prices,
    IAlertStore alerts,
    IAuditLog audit,
    IOptions<PassOptions> options,
    IUnitOfWork unitOfWork,
    TimeProvider clock) : ICommandHandler<RejectPassRequestCommand, ClubPassRequestDto>
{
    public async Task<ClubPassRequestDto> Handle(RejectPassRequestCommand command, CancellationToken cancellationToken)
    {
        var (club, request) = await ClubPassRequests.OwnedAsync(command.RequestId, currentUser, clubs, requests, cancellationToken);

        var now = clock.GetUtcNow();
        request.Reject(now);
        await PassRequestAlerts.ResolveAsync(request, alerts, now, cancellationToken);
        await PassRequestAlerts.AnswerAsync(request, null, club, matches, teams, players, coaches, clubs, alerts, now, cancellationToken);
        var fixture = await matches.GetByIdAsync(request.MatchId, cancellationToken) is { } match ? await PassSentAlerts.FixtureAsync(match, teams, cancellationToken) : "un partido";
        await audit.RecordAsync(AuditAction.PassRequestRejected, $"Solicitud de {request.RequesterName} para {fixture}", club.Id, $"Solicitud {request.Id}", cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return (await ClubPassRequests.MapAsync(club, [request], matches, teams, videos, passes, prices, options.Value.Currency, cancellationToken))[0];
    }
}
