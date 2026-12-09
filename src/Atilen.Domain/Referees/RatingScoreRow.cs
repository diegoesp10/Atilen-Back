namespace Atilen.Domain.Referees;

public sealed record RatingScoreRow(Guid MatchId, Guid RefereeId, int Score);
