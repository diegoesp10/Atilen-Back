using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Squads;

namespace Atilen.Application.Squads.Injuries;

internal static class BodySiteCatalog
{
    // De la cabeza a los pies y, en cada zona, en su orden.
    public static IEnumerable<BodySite> Sorted(IEnumerable<BodySite> sites) =>
        sites.OrderBy(s => s.Region).ThenBy(s => s.SortOrder).ThenBy(s => s.Label, StringComparer.CurrentCultureIgnoreCase);

    public static async Task<InjuryDetail> DetailAsync(
        IBodySiteStore sites, string? site, BodySide? side, InjuryGrade? grade, InjuryMechanism? mechanism, CancellationToken cancellationToken)
    {
        BodySite? found = null;
        if (!string.IsNullOrWhiteSpace(site))
            found = await sites.GetByCodeAsync(site.Trim(), cancellationToken) ?? throw new DomainException(ErrorCode.InjurySiteNotFound, site.Trim());
        return new InjuryDetail(found, side, grade, mechanism);
    }
}
