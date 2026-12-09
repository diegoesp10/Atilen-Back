using Atilen.Application.Abstractions.Identity;

namespace Atilen.Application.Tests.Support;

// Un visitante sin sesión.
internal sealed record Anonymous : ICurrentUser
{
    public bool IsAuthenticated => false;
    public Guid? UserId => null;
    public AccountType? AccountType => null;
    public Guid? PlayerId => null;
    public Guid? CoachId => null;
    public Guid? ClubId => null;
}
