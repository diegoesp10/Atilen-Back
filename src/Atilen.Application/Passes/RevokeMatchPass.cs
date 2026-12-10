using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Audit;
using Atilen.Application.Common;
using Atilen.Domain.Alerts;
using Atilen.Domain.Audit;
using Atilen.Domain.Clubs;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Matches;
using Atilen.Domain.Passes;
using Atilen.Domain.Performances;
using Atilen.Domain.Squads;
using Atilen.Domain.Teams;
using Atilen.Domain.Videos;
using Microsoft.Extensions.Options;

namespace Atilen.Application.Passes;

public sealed record RevokeMatchPassCommand(Guid SquadId, Guid MatchId, Guid PassId) : ICommand<MatchPassesDto>;

internal sealed class RevokeMatchPassHandler(
    ICurrentUser currentUser,
    ISquadStore squads,
    IClubStore clubs,
    IMatchStore matches,
    IMatchPassStore passes,
    IMatchPassPriceStore prices,
    IMatchVideoStore videos,
    IPerformanceStore performances,
    IClubPayoutAccountStore accounts,
    IAlertStore alerts,
    ITeamStore teams,
    IAuditLog audit,
    IOptions<PassOptions> options,
    IUnitOfWork unitOfWork,
    TimeProvider clock) : ICommandHandler<RevokeMatchPassCommand, MatchPassesDto>
{
    public async Task<MatchPassesDto> Handle(RevokeMatchPassCommand command, CancellationToken cancellationToken)
    {
        var squad = await Resolvers.SquadForGrantingAccessAsync(squads, currentUser, clubs, command.SquadId, clock, cancellationToken);
        var club = await PassContext.OwnerClubAsync(squad, clubs, cancellationToken);
        var match = await PassContext.PlayedMatchOfSquadAsync(squad, command.MatchId, matches, clock, cancellationToken);

        var pass = await passes.GetByIdAsync(command.PassId, cancellationToken);
        if (pass is null || pass.SquadId != squad.Id || pass.MatchId != match.Id)
            throw new NotFoundException(ErrorCode.PassNotFound);

        var now = clock.GetUtcNow();
        pass.Revoke(now);
        await PassSentAlerts.ResolveAsync(pass, alerts, now, cancellationToken);
        await audit.RecordAsync(AuditAction.PassRevoked, await PassAuditText.DescribeAsync(pass, match, teams, cancellationToken), club.Id, PassAuditText.Detail(pass), cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return await MatchPasses.ListAsync(squad, club, match, true, options.Value, passes, prices, videos, performances, accounts, clock, cancellationToken);
    }
}
