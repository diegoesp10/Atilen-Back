using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Domain.Clubs;
using Atilen.Domain.Matches;
using Atilen.Domain.Passes;
using Atilen.Domain.Teams;
using Atilen.Domain.Videos;
using Microsoft.Extensions.Options;

namespace Atilen.Application.Passes;

public sealed record ListClubPassRequestsQuery : IQuery<IReadOnlyList<ClubPassRequestDto>>;

internal sealed class ListClubPassRequestsHandler(
    ICurrentUser currentUser,
    IClubStore clubs,
    IMatchPassRequestStore requests,
    IMatchStore matches,
    ITeamStore teams,
    IMatchVideoStore videos,
    IMatchPassStore passes,
    IMatchPassPriceStore prices,
    IOptions<PassOptions> options) : IQueryHandler<ListClubPassRequestsQuery, IReadOnlyList<ClubPassRequestDto>>
{
    private const int DecidedShown = 50;

    public async Task<IReadOnlyList<ClubPassRequestDto>> Handle(ListClubPassRequestsQuery query, CancellationToken cancellationToken)
    {
        var club = await Resolvers.CurrentClubAsync(currentUser, clubs, cancellationToken);
        var all = await requests.GetByClubAsync(club.Id, cancellationToken);

        var shown = all.Where(r => r.IsPending).OrderBy(r => r.CreatedAt)
            .Concat(all.Where(r => !r.IsPending).OrderByDescending(r => r.DecidedAt ?? r.CreatedAt).Take(DecidedShown))
            .ToList();

        return await ClubPassRequests.MapAsync(club, shown, matches, teams, videos, passes, prices, options.Value.Currency, cancellationToken);
    }
}
