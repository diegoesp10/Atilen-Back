using Atilen.Domain.Clubs;
using Atilen.Domain.Matches;
using Atilen.Domain.Passes;
using Atilen.Domain.Performances;
using Atilen.Domain.Squads;
using Atilen.Domain.Videos;

namespace Atilen.Application.Passes;

internal static class MatchPasses
{
    // canGive: quien pregunta puede dar y revocar pases de la plantilla (SquadAccess.CanGrantAccessAsync); el resto de su
    // cuerpo técnico ve los mismos pases, pero sin poder revocarlos.
    public static async Task<MatchPassesDto> ListAsync(
        Squad squad, Club club, Match match, bool canGive, PassOptions options, IMatchPassStore passes, IMatchPassPriceStore prices,
        IMatchVideoStore videos, IPerformanceStore performances, IClubPayoutAccountStore accounts, TimeProvider clock,
        CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var price = await PassContext.PricesAsync(club, squad.Id, match.Id, prices, cancellationToken);
        var hasVideo = (await videos.GetByMatchAsync(match.Id, cancellationToken)).Any(v => v.SquadId == squad.Id);
        var hasSheet = (await performances.GetBySquadAndMatchAsync(squad.Id, match.Id, cancellationToken)).Count > 0;
        var list = (await passes.GetBySquadMatchAsync(squad.Id, match.Id, cancellationToken))
            .OrderByDescending(p => p.CreatedAt)
            .Select(p => PassContext.ToDto(p, now))
            .Select(p => p with { CanRevoke = p.CanRevoke && canGive })
            .ToList();

        return new MatchPassesDto(squad.Id, match.Id, price.Sheet, price.Video, options.Currency, options.ClubSharePercent,
            hasSheet, hasVideo, squad.Visibility == SquadVisibility.Public, await PassSelling.CanChargeAsync(club.Id, accounts, cancellationToken), list,
            canGive);
    }
}
