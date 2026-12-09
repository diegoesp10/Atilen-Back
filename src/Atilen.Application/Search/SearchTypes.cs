namespace Atilen.Application.Search;

public static class SearchTypes
{
    public const string Competition = "competition";
    public const string Team = "team";
    public const string Club = "club";
    public const string Player = "player";
    public const string Match = "match";
    public const string Squad = "squad";
    public const string Referee = "referee";
    public const string Coach = "coach";

    public static readonly IReadOnlyDictionary<string, string> Labels = new Dictionary<string, string>
    {
        [Squad] = "Tus plantillas",
        [Competition] = "Ligas",
        [Team] = "Equipos",
        [Club] = "Clubes",
        [Player] = "Jugadores",
        [Coach] = "Cuerpo técnico",
        [Match] = "Partidos",
        [Referee] = "Árbitros",
    };

    public static bool IsKnown(string type) => Labels.ContainsKey(type);
}
