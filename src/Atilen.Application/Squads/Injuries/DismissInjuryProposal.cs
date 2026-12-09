using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Application.Trainings;
using Atilen.Domain.Alerts;
using Atilen.Domain.Clubs;
using Atilen.Domain.Coaches;
using Atilen.Domain.Common;
using Atilen.Domain.Matches;
using Atilen.Domain.Squads;
using Atilen.Domain.Teams;

namespace Atilen.Application.Squads.Injuries;

public sealed record DismissInjuryProposalCommand(Guid SquadId, Guid ProposalId) : ICommand<IReadOnlyList<InjuryProposalDto>>;

internal sealed class DismissInjuryProposalHandler(
    ICurrentUser currentUser, ISquadStore squads, ICoachStore coaches, IClubStore clubs, IInjuryProposalStore proposals, IMatchStore matches,
    ITeamStore teams, IInjuryTypeStore types, IBodySiteStore sites, IAlertStore alerts, IUnitOfWork unitOfWork, TimeProvider clock)
    : ICommandHandler<DismissInjuryProposalCommand, IReadOnlyList<InjuryProposalDto>>
{
    public async Task<IReadOnlyList<InjuryProposalDto>> Handle(DismissInjuryProposalCommand command, CancellationToken cancellationToken)
    {
        var squad = await Resolvers.SquadForStaffAsync(squads, currentUser, clubs, command.SquadId, clock, cancellationToken);
        var proposal = await InjuryProposalAccess.PendingOfAsync(squad, command.ProposalId, proposals, cancellationToken);

        var editor = await Resolvers.CurrentEditorAsync(currentUser, coaches, clubs, cancellationToken);
        proposal.Dismiss(editor, clock.GetUtcNow());
        await StaffAlerts.ResolveAsync(squad, clubs, alerts, InjuryProposalAccess.KeyFor(proposal.Id), clock, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return await InjuryProposalAccess.ListAsync(squad, proposals, matches, teams, types, sites, cancellationToken);
    }
}
