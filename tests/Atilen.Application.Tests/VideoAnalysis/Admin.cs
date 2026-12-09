using Atilen.Application.Abstractions.Identity;

namespace Atilen.Application.Tests.VideoAnalysis;

internal sealed record Admin(Guid? UserId) : ICurrentUser
{
    public bool IsAuthenticated => true;
    public AccountType? AccountType => null;
    public Guid? PlayerId => null;
    public Guid? CoachId => null;
    public Guid? ClubId => null;
    public bool IsAdmin => true;
}
