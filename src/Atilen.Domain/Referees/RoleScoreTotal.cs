namespace Atilen.Domain.Referees;

// Notas (solo las puntuadas) de un árbitro en una función: cuántas y su suma.
public sealed record RoleScoreTotal(Guid RefereeId, OfficialRole Role, int Count, int Sum);
