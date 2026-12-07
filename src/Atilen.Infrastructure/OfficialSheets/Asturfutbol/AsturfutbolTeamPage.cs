using System.Text.RegularExpressions;

namespace Atilen.Infrastructure.OfficialSheets.Asturfutbol;

internal static partial class AsturfutbolPages
{
    // La ficha del equipo (NFG_VisEquipos) trae, además de sus datos de contacto, una tabla por cada grupo de personas con
    // licencia: «Jugadores (23)», «Técnicos (2)», «Delegados (2)», «Auxiliares (2)». Cada una, una cabecera y una fila por
    // persona con su nombre «APELLIDOS, NOMBRE» (de un menor, solo el nombre de pila) seguido de espacios duros. De la
    // página solo se lee la de jugadores: los datos de contacto del club no se tocan.
    [GeneratedRegex(@"<th[^>]*>(?<head>.*?)</th>\s*</tr>\s*</thead>(?<body>.*?)</table>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex LicenceTablePattern();

    [GeneratedRegex(@"<td[^>]*>(?<cell>.*?)</td>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex CellPattern();

    [GeneratedRegex(@"^Jugadores\b", RegexOptions.IgnoreCase)]
    private static partial Regex PlayersHeadPattern();

    // Los jugadores con ficha del equipo, en el orden de la página; null si no es la ficha de un equipo (sin tabla de
    // jugadores), una lista vacía si la tiene sin nadie.
    public static IReadOnlyList<string>? ParseTeamPlayers(string html)
    {
        foreach (Match table in LicenceTablePattern().Matches(html))
        {
            if (!PlayersHeadPattern().IsMatch(CellText(table.Groups["head"].Value))) continue;

            return CellPattern().Matches(table.Groups["body"].Value)
                .Select(cell => CellText(cell.Groups["cell"].Value))
                .Where(name => name.Length > 0)
                .Select(name => Cap(name, 150))
                .ToList();
        }
        return null;
    }
}
