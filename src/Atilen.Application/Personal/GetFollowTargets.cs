using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Application.Licensing;
using Atilen.Domain.Follows;

namespace Atilen.Application.Personal;

public sealed record GetFollowTargetsQuery : IQuery<FollowTargetsDto>;

// Para los botones «Seguir» de las fichas de equipos y jugadores: qué sigue ya la cuenta y si puede seguir. Cualquier
// cuenta con sesión puede preguntarlo; a la que no puede seguir se le contesta que no, sin error.
internal sealed class GetFollowTargetsHandler(ICurrentUser currentUser, ILicenseGate gate, IFollowStore follows)
    : IQueryHandler<GetFollowTargetsQuery, FollowTargetsDto>
{
    public async Task<FollowTargetsDto> Handle(GetFollowTargetsQuery query, CancellationToken cancellationToken)
    {
        if (!currentUser.IsAuthenticated) throw new UnauthenticatedException();
        if (PersonalAccess.OwnerOf(currentUser) is not { } owner || !await gate.HasAccountLicenseAsync(currentUser, cancellationToken))
            return new FollowTargetsDto(false, Follow.MaxPerAccount, []);

        var list = await follows.GetByOwnerAsync(owner, cancellationToken);
        return new FollowTargetsDto(true, Follow.MaxPerAccount, list.Select(f => new FollowRefDto(f.Id, f.Kind, f.TeamId, f.RosterEntryId)).ToList());
    }
}
