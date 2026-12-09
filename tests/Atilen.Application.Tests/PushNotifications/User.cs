using Atilen.Application.Abstractions.Identity;

namespace Atilen.Application.Tests.PushNotifications;

internal sealed record User(Guid Id, AccountType? Type, bool Admin = false) : ICurrentUser
{
    public bool IsAuthenticated => true;
    public Guid? UserId => Id;
    public AccountType? AccountType => Type;
    public Guid? PlayerId => null;
    public Guid? CoachId => null;
    public Guid? ClubId => null;
    public bool IsAdmin => Admin;
}
