using Atilen.Application.Abstractions.Messaging;
using Atilen.Domain.Squads;

namespace Atilen.Application.Squads.Injuries;

public sealed record ListInjuryTypesQuery : IQuery<IReadOnlyList<InjuryTypeDto>>;

// Todos, también los retirados (marcados): no se ofrecen para lesiones nuevas, pero la lesión que ya tiene uno se corrige
// con lo que pregunta (su sitio y su lado).
internal sealed class ListInjuryTypesHandler(IInjuryTypeStore types) : IQueryHandler<ListInjuryTypesQuery, IReadOnlyList<InjuryTypeDto>>
{
    public async Task<IReadOnlyList<InjuryTypeDto>> Handle(ListInjuryTypesQuery query, CancellationToken cancellationToken) =>
        InjuryTypeCatalog.Sorted(await types.GetAllAsync(cancellationToken)).Select(InjuryMapper.ToDto).ToList();
}
