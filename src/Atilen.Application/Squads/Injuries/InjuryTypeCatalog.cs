using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Squads;

namespace Atilen.Application.Squads.Injuries;

internal static class InjuryTypeCatalog
{
    public static IEnumerable<InjuryTypeDefinition> Sorted(IEnumerable<InjuryTypeDefinition> types) =>
        types.OrderBy(t => t.SortOrder).ThenBy(t => t.Label, StringComparer.CurrentCultureIgnoreCase);

    public static async Task<InjuryTypeDefinition> ForInjuryAsync(IInjuryTypeStore types, string code, CancellationToken cancellationToken) =>
        await types.GetByCodeAsync(code.Trim(), cancellationToken) ?? throw new DomainException(ErrorCode.InjuryInvalidType);
}
