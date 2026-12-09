using Atilen.Application.Abstractions.Identity;

namespace Atilen.Application.Tests.Highlights;

internal sealed record User(Guid? UserId, Guid? PlayerId = null, Guid? CoachId = null, Guid? ClubId = null) : ICurrentUser
{
    public bool IsAuthenticated => true;
    public AccountType? AccountType => PlayerId != null ? Abstractions.Identity.AccountType.Player
        : CoachId != null ? Abstractions.Identity.AccountType.Coach
        : Abstractions.Identity.AccountType.Club;
}
