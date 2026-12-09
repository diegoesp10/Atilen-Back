namespace Atilen.Domain.OfficialSheets;

public sealed record OfficialSheetData(
    string? Referee,
    string HomeTeamName,
    string AwayTeamName,
    int? HomeGoals,
    int? AwayGoals,
    IReadOnlyList<OfficialLineData> Lines,
    IReadOnlyList<OfficialEventData> Events,
    // Equipo arbitral completo (árbitro, asistentes y cuarto árbitro si lo hay).
    IReadOnlyList<Referees.MatchOfficialData>? Officials = null,
    // Cuerpo técnico de los dos equipos; null si la fuente no lo publica (entonces no se toca el guardado).
    IReadOnlyList<OfficialStaffData>? Staff = null);
