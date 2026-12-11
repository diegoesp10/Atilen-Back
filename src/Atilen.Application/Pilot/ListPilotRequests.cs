using Atilen.Application.Abstractions.Messaging;
using Atilen.Domain.Clubs;
using Atilen.Domain.Pilot;

namespace Atilen.Application.Pilot;

public sealed record ListPilotRequestsQuery : IQuery<IReadOnlyList<PilotRequestDto>>;

// Las más recientes primero, con el código de la invitación de las ya invitadas.
internal sealed class ListPilotRequestsHandler(IPilotRequestStore requests, IClubInvitationStore invitations)
    : IQueryHandler<ListPilotRequestsQuery, IReadOnlyList<PilotRequestDto>>
{
    public async Task<IReadOnlyList<PilotRequestDto>> Handle(ListPilotRequestsQuery query, CancellationToken cancellationToken)
    {
        var all = await requests.GetAllAsync(cancellationToken);
        var codes = all.Any(r => r.InvitationId is not null)
            ? (await invitations.GetAllAsync(cancellationToken)).ToDictionary(i => i.Id, i => i.Code)
            : [];
        return all.Select(r => PilotRequestMapper.ToDto(r, r.InvitationId is { } id ? codes.GetValueOrDefault(id) : null)).ToList();
    }
}
