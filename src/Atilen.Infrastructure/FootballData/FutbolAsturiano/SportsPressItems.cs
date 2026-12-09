using System.Globalization;
using System.Text.Json;
using Atilen.Application.Abstractions.FootballData;
using Atilen.Domain.Players;

namespace Atilen.Infrastructure.FootballData.FutbolAsturiano;

internal static class SportsPressItems
{
    public static TeamSnapshot? ToTeam(JsonElement item)
    {
        var id = Json.GetInt(item, "id");
        var name = Json.GetRenderedTitle(item);
        if (id is null || name.Length == 0) return null;

        return new TeamSnapshot(
            id.Value.ToString(CultureInfo.InvariantCulture),
            name,
            TeamNames.ShortName(name, Json.GetString(item, "abbreviation")),
            Json.GetCrestUrl(item));
    }

    public static string SeasonKey(string label)
    {
        var digits = new string(label.Where(char.IsDigit).ToArray());
        return digits.Length == 6 ? digits[..4] + digits[..2] + digits[4..] : digits;
    }

    public static Position? MapPosition(string name)
    {
        var n = name.ToLowerInvariant();

        if (n.Contains("portero") || n.Contains("guardameta")) return Position.Goalkeeper;
        if (n.Contains("defensa") || n.Contains("lateral") || n.Contains("central") || n.Contains("carrilero")) return Position.Defender;
        if (n.Contains("medio") || n.Contains("centrocampista") || n.Contains("interior") || n.Contains("pivote") || n.Contains("volante")) return Position.Midfielder;
        if (n.Contains("delantero") || n.Contains("extremo") || n.Contains("punta") || n.Contains("ariete")) return Position.Forward;

        return null;
    }
}
