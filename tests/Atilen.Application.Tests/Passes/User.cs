using Atilen.Application.Abstractions.Identity;

namespace Atilen.Application.Tests.Passes;

internal sealed record User(AccountType Type, Guid? CoachId = null, Guid? ClubId = null, Guid? PlayerId = null) : ICurrentUser
{
    public bool IsAuthenticated => true;
    public Guid? UserId { get; init; } = Guid.NewGuid();
    public AccountType? AccountType => Type;
}
