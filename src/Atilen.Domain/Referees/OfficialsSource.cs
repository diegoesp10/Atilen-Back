namespace Atilen.Domain.Referees;

// Partido y código con el que pedir su equipo arbitral a una web (el del acta o el del proveedor de datos).
public sealed record OfficialsSource(Guid MatchId, string ExternalId);
