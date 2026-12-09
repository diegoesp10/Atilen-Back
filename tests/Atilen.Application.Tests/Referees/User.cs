using Atilen.Application.Abstractions.Identity;

namespace Atilen.Application.Tests.Referees;

internal sealed record User(Guid? PlayerId = null, Guid? CoachId = null, Guid? ClubId = null) : ICurrentUser
{
    public bool IsAuthenticated => true;
    public Guid? UserId => Guid.Empty;
    public AccountType? AccountType => PlayerId != null ? Abstractions.Identity.AccountType.Player
        : CoachId != null ? Abstractions.Identity.AccountType.Coach : Abstractions.Identity.AccountType.Club;
}
