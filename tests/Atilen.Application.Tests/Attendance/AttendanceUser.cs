using Atilen.Application.Abstractions.Identity;

namespace Atilen.Application.Tests.Attendance;

internal sealed record AttendanceUser(
    Guid? UserId, Guid? ClubId = null, Guid? CoachId = null, Guid? PlayerId = null, AccountType? Type = null, bool Admin = false) : ICurrentUser
{
    public bool IsAuthenticated => UserId is not null;
    public AccountType? AccountType => Type;
    public bool IsAdmin => Admin;
}
