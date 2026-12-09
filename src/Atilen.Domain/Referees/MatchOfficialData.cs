namespace Atilen.Domain.Referees;

// Un miembro del equipo arbitral tal como lo publica una web (nombre en su formato y, si lo hay, su slug).
public sealed record MatchOfficialData(OfficialRole Role, string Name, string? Slug = null);
