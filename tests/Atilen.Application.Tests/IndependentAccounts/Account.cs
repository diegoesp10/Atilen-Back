using Atilen.Application.Abstractions.Identity;

namespace Atilen.Application.Tests.IndependentAccounts;

internal sealed record Account(Guid? PlayerId = null, Guid? CoachId = null, Guid? ClubId = null) : ICurrentUser
{
    public bool IsAuthenticated => true;
    public Guid? UserId { get; } = Guid.NewGuid();
    public AccountType? AccountType => PlayerId is not null ? Abstractions.Identity.AccountType.Player
        : CoachId is not null ? Abstractions.Identity.AccountType.Coach
        : Abstractions.Identity.AccountType.Club;
}
