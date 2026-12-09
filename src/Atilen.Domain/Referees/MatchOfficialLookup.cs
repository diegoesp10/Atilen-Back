namespace Atilen.Domain.Referees;

// Cuándo se buscó en futbolasturiano.es el equipo arbitral de un partido sin él, para no pedir su página cada hora.
public sealed class MatchOfficialLookup
{
    public Guid MatchId { get; private set; }
    public DateTimeOffset CheckedAt { get; private set; }
    public int Attempts { get; private set; }

    private MatchOfficialLookup() { }

    public static MatchOfficialLookup First(Guid matchId, DateTimeOffset now) => new() { MatchId = matchId, CheckedAt = now, Attempts = 1 };

    public void Again(DateTimeOffset now)
    {
        CheckedAt = now;
        Attempts++;
    }
}
