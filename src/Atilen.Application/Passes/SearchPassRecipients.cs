using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Domain.Clubs;
using Atilen.Domain.Coaches;
using Atilen.Domain.Passes;
using Atilen.Domain.Players;
using Atilen.Domain.Squads;
using Atilen.Domain.Teams;
using FluentValidation;

namespace Atilen.Application.Passes;

public sealed record SearchPassRecipientsQuery(Guid SquadId, string? Q) : IQuery<IReadOnlyList<PassRecipientDto>>;

internal sealed class SearchPassRecipientsValidator : AbstractValidator<SearchPassRecipientsQuery>
{
    public SearchPassRecipientsValidator()
    {
        RuleFor(x => x.SquadId).NotEmpty();
        RuleFor(x => x.Q).MaximumLength(100);
    }
}

internal sealed class SearchPassRecipientsHandler(
    ICurrentUser currentUser,
    ISquadStore squads,
    IClubStore clubs,
    ICoachStore coaches,
    IPlayerStore players,
    ICoachAppointmentStore appointments,
    IMatchPassStore passes,
    IMatchPassRequestStore requests,
    ITeamStore teams,
    TimeProvider clock) : IQueryHandler<SearchPassRecipientsQuery, IReadOnlyList<PassRecipientDto>>
{
    public async Task<IReadOnlyList<PassRecipientDto>> Handle(SearchPassRecipientsQuery query, CancellationToken cancellationToken)
    {
        var squad = await Resolvers.SquadForGrantingAccessAsync(squads, currentUser, clubs, query.SquadId, clock, cancellationToken);
        var owner = await PassContext.OwnerClubAsync(squad, clubs, cancellationToken);
        return await PassRecipients.SearchAsync(
            squad, owner, query.Q, currentUser, new(clubs, coaches, players, appointments, squads, passes, requests, teams), clock, cancellationToken);
    }
}
