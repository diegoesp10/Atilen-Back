using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;

namespace Atilen.Application.Auth.Passkeys;

// Los dispositivos con los que la cuenta puede entrar con huella o cara, del más reciente al más antiguo.
public sealed record ListPasskeysQuery : IQuery<IReadOnlyList<PasskeyDto>>;

internal sealed class ListPasskeysHandler(ICurrentUser currentUser, IPasskeys passkeys) : IQueryHandler<ListPasskeysQuery, IReadOnlyList<PasskeyDto>>
{
    public async Task<IReadOnlyList<PasskeyDto>> Handle(ListPasskeysQuery query, CancellationToken cancellationToken)
    {
        var userId = PasskeyAccess.AccountOf(currentUser);
        var stored = await passkeys.ListAsync(userId, cancellationToken);
        return stored.OrderByDescending(p => p.CreatedAt).Select(p => p.ToDto()).ToList();
    }
}
