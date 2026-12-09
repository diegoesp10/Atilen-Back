using Atilen.Application.Abstractions.Identity;

namespace Atilen.Application.Tests.VideoAnalysis;

internal sealed record User(Guid? PlayerId = null, Guid? CoachId = null, Guid? ClubId = null, Guid? UserId = null) : ICurrentUser
{
    public bool IsAuthenticated => true;
    public AccountType? AccountType => CoachId != null ? Abstractions.Identity.AccountType.Coach : Abstractions.Identity.AccountType.Club;
}
