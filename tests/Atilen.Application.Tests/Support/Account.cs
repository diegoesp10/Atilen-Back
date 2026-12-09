using Atilen.Application.Abstractions.Identity;

namespace Atilen.Application.Tests.Support;

// La cuenta con sesión de los tests: cada prueba dice qué perfil tiene (jugador, técnico, club), su tipo y si es el
// administrador.
internal sealed record Account(Guid? PlayerId = null, Guid? CoachId = null, Guid? ClubId = null, Guid? UserId = null, AccountType? Type = null, bool Admin = false) : ICurrentUser
{
    public bool IsAuthenticated => true;
    public AccountType? AccountType => Type;
    public bool IsAdmin => Admin;
}
