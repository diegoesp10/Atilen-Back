namespace Atilen.Application.Attendance;

// Quién lleva la taquilla en esta petición: la cuenta del club (por el partido) o quien tiene el enlace de la puerta.
public abstract record BoxOfficeKey
{
    private BoxOfficeKey() { }

    public sealed record OfClub(Guid MatchId) : BoxOfficeKey;

    public sealed record OfDoor(string Token) : BoxOfficeKey;
}
