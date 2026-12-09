using System.Globalization;
using System.Text.RegularExpressions;
using AngleSharp.Dom;
using Atilen.Application.Abstractions.OfficialSheets;
using Atilen.Domain.Common;
using Atilen.Domain.Referees;

namespace Atilen.Infrastructure.OfficialSheets.Asturfutbol;

internal static partial class AsturfutbolPages
{
    // ------------------------------------------------------------------ jornada

    [GeneratedRegex(@"CodActa=(?<code>\d+)", RegexOptions.IgnoreCase)]
    private static partial Regex SheetCodePattern();

    [GeneratedRegex(@"Codigo_Equipo=(?<code>\d+)", RegexOptions.IgnoreCase)]
    private static partial Regex TeamCodePattern();

    [GeneratedRegex(@"(?<d>\d{1,2})-(?<m>\d{1,2})-(?<y>\d{4})")]
    private static partial Regex DatePattern();

    [GeneratedRegex(@"\b(?<h>\d{1,2}):(?<mi>\d{2})\b")]
    private static partial Regex TimePattern();

    public static IReadOnlyList<OfficialFixture> ParseMatchday(string html)
    {
        var document = Parser.ParseDocument(html);
        var result = new List<OfficialFixture>();

        foreach (var table in document.QuerySelectorAll("#divResultados_ table, .table-borderless table"))
        {
            var teamLinks = table.QuerySelectorAll("a[href*='Codigo_Equipo=']")
                .Where(a => a.Closest("table") == table)
                .ToList();
            if (teamLinks.Count != 2) continue;

            var sheetLink = table.QuerySelectorAll("a[href*='CodActa=']").FirstOrDefault(a => a.Closest("table") == table);
            var sheetCode = sheetLink is null ? null : SheetCodePattern().Match(sheetLink.GetAttribute("href") ?? string.Empty).Groups["code"].Value;

            var schedule = table.QuerySelectorAll(".horario").Select(s => Clean(s.TextContent)).ToList();
            DateOnly? date = null;
            TimeOnly? time = null;

            foreach (var text in schedule)
            {
                if (date is null && DatePattern().Match(text) is { Success: true } d)
                    date = new DateOnly(Number(d.Groups["y"]), Number(d.Groups["m"]), Number(d.Groups["d"]));
                if (time is null && TimePattern().Match(text) is { Success: true } t)
                    time = new TimeOnly(Number(t.Groups["h"]), Number(t.Groups["mi"]));
            }

            result.Add(new OfficialFixture(
                Clean(teamLinks[0].TextContent), TeamCode(teamLinks[0]),
                Clean(teamLinks[1].TextContent), TeamCode(teamLinks[1]),
                date, time,
                string.IsNullOrEmpty(sheetCode) ? null : sheetCode,
                FixtureOfficials(table)));
        }

        return result;
    }

    // Bajo cada partido de la jornada: «<strong>Árbitro: </strong>&nbsp;Apellidos, Nombre» (antes del partido, el
    // designado). Si algún día publica también los asistentes con su etiqueta, se leen igual.
    private static IReadOnlyList<MatchOfficialData> FixtureOfficials(IElement table)
    {
        var officials = new List<MatchOfficialData>();
        foreach (var label in table.QuerySelectorAll("strong").Where(s => s.Closest("table") == table))
        {
            if (FixtureRole(Clean(label.TextContent).TrimEnd(':', ' ')) is not { } role || officials.Any(o => o.Role == role)) continue;

            // El nombre es el texto que sigue a la etiqueta, hasta la siguiente etiqueta.
            var text = new System.Text.StringBuilder();
            for (var node = label.NextSibling; node is not null && node is not IElement { LocalName: "strong" or "div" or "br" }; node = node.NextSibling)
                text.Append(node.TextContent);
            var name = Clean(text.ToString());
            if (name.Length > 0) officials.Add(new MatchOfficialData(role, name));
        }
        return officials;
    }

    private static OfficialRole? FixtureRole(string label) => NameNormalizer.Normalize(label) switch
    {
        "arbitro" or "arbitro principal" => OfficialRole.Referee,
        "arbitro asistente 1" or "asistente 1" or "1 asistente" or "asistente 1o" => OfficialRole.AssistantReferee1,
        "arbitro asistente 2" or "asistente 2" or "2 asistente" or "asistente 2o" => OfficialRole.AssistantReferee2,
        "cuarto arbitro" or "4 arbitro" => OfficialRole.FourthOfficial,
        _ => null,
    };

    private static string? TeamCode(IElement link)
    {
        var code = TeamCodePattern().Match(link.GetAttribute("href") ?? string.Empty).Groups["code"].Value;
        return code.Length > 0 ? code : null;
    }

    // Las cifras de la fecha y la hora: formato de máquina, sin cultura.
    private static int Number(Group digits) => int.Parse(digits.Value, CultureInfo.InvariantCulture);
}
