namespace Atilen.Domain.Referees;

// Lo justo de cada designación para las cifras por categoría: la temporada y la fecha salen de su partido (null si ya no está).
public sealed record OfficialAppearanceRow(Guid MatchId, Guid RefereeId, OfficialRole Role, Guid? SeasonId, DateTimeOffset? KickoffAt);
