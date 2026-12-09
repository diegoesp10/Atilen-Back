using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;

namespace Atilen.Domain.Referees;

// Un miembro del equipo arbitral de un partido: una fila por función. Source es la web de la que salió (la federación
// manda sobre futbolasturiano.es, que solo completa lo que falta).
public sealed class MatchOfficial : Entity
{
    public Guid MatchId { get; private set; }
    public Guid RefereeId { get; private set; }
    public OfficialRole Role { get; private set; }
    public string Source { get; private set; } = string.Empty;
    public DateTimeOffset UpdatedAt { get; private set; }

    private MatchOfficial() { }

    public static MatchOfficial Assign(Guid matchId, Guid refereeId, OfficialRole role, string source, DateTimeOffset now)
    {
        if (!Enum.IsDefined(role)) throw new DomainException(ErrorCode.RefereeRoleInvalid);
        return new MatchOfficial
        {
            Id = NewId(),
            MatchId = Guard.NotEmpty(matchId, nameof(matchId)),
            RefereeId = Guard.NotEmpty(refereeId, nameof(refereeId)),
            Role = role,
            Source = Guard.NotEmpty(source, "fuente", 40),
            UpdatedAt = now,
        };
    }

    public void Reassign(Guid refereeId, string source, DateTimeOffset now)
    {
        RefereeId = Guard.NotEmpty(refereeId, nameof(refereeId));
        Source = Guard.NotEmpty(source, "fuente", 40);
        UpdatedAt = now;
    }
}
