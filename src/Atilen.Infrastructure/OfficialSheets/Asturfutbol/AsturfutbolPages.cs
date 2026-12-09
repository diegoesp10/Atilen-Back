using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using Atilen.Domain.Common;
using Atilen.Domain.OfficialSheets;

namespace Atilen.Infrastructure.OfficialSheets.Asturfutbol;

internal static partial class AsturfutbolPages
{
    private static readonly HtmlParser Parser = new();

    // ------------------------------------------------------------------ catálogos

    public static IReadOnlyList<CatalogEntry> ParseSelect(string html, string selectName)
    {
        var document = Parser.ParseDocument(html);
        var select = document.QuerySelector($"select[name='{selectName}']");
        if (select is null) return [];

        return select.QuerySelectorAll("option")
            .Select(o => new CatalogEntry(o.GetAttribute("value")?.Trim() ?? string.Empty, Clean(o.TextContent)))
            .Where(e => e.Code.Length > 0 && e.Code != "0" && e.Name.Length > 0)
            .ToList();
    }

    [GeneratedRegex("""new Array\((?<items>(?:"[^"]*"\s*,?\s*)+)\)""")]
    private static partial Regex JsArrayPattern();

    [GeneratedRegex("\"(?<item>[^\"]*)\"")]
    private static partial Regex JsStringPattern();

    public static IReadOnlyList<CatalogEntry> ParseJsArray(string script)
    {
        var match = JsArrayPattern().Match(script);
        if (!match.Success) return [];

        var items = JsStringPattern().Matches(match.Groups["items"].Value).Select(m => m.Groups["item"].Value).ToList();
        var result = new List<CatalogEntry>();

        for (var i = 0; i + 1 < items.Count; i += 2)
        {
            var code = items[i].Trim();
            var name = Clean(items[i + 1]);
            if (code.Length > 0 && code != "0" && name.Length > 0)
                result.Add(new CatalogEntry(code, name));
        }

        return result;
    }

    // ------------------------------------------------------------------ utilidades

    private static IElement? NextTable(IElement header)
    {
        for (var sibling = header.NextElementSibling; sibling is not null; sibling = sibling.NextElementSibling)
        {
            if (sibling.TagName.Equals("TABLE", StringComparison.OrdinalIgnoreCase)) return sibling;
            if (sibling.TagName is "H4" or "H5") return null;
        }
        return null;
    }

    private static IEnumerable<IElement> TablesAfter(IElement header)
    {
        for (var sibling = header.NextElementSibling; sibling is not null; sibling = sibling.NextElementSibling)
        {
            if (sibling.TagName is "H4" or "H5") yield break;
            if (sibling.TagName.Equals("TABLE", StringComparison.OrdinalIgnoreCase)) yield return sibling;
        }
    }

    private static List<string> Cells(IElement row) =>
        row.QuerySelectorAll("td").Select(c => Clean(c.TextContent)).Where(t => t.Length > 0).ToList();

    private static (int? Shirt, string Name) SplitShirt(List<string> cells)
    {
        int? shirt = null;
        string name = string.Empty;

        foreach (var cell in cells)
        {
            if (shirt is null && int.TryParse(cell, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number))
                shirt = number;
            else if (name.Length == 0 && cell.Any(char.IsLetter))
                name = cell;
        }

        return (shirt, name);
    }

    // Un minuto imposible (la federación escribe 999' cuando no lo anota) se lee como "sin minuto".
    private const int MaxMinute = 130;

    private static (int? Minute, int? Extra, string Name) SplitMinute(string text)
    {
        var match = MinutePattern().Match(text);
        if (!match.Success)
            return (null, null, Clean(text));

        var minute = int.Parse(match.Groups["min"].Value, CultureInfo.InvariantCulture);
        int? extra = match.Groups["extra"].Success ? int.Parse(match.Groups["extra"].Value, CultureInfo.InvariantCulture) : null;
        var name = Clean(text.Remove(match.Index, match.Length));
        return minute > MaxMinute ? (null, null, name) : (minute, extra, name);
    }

    private static SheetLineBuilder? Find(List<SheetLineBuilder> lines, MatchSide? side, int? shirt, string name)
    {
        var normalized = NameNormalizer.Normalize(name.Replace(',', ' '));
        var candidates = lines.Where(l => side is null || l.Side == side).ToList();

        return candidates.FirstOrDefault(l => l.NormalizedName == normalized)
            ?? (shirt is { } s ? candidates.FirstOrDefault(l => l.Shirt == s) : null);
    }

    private static string Clean(string text) =>
        Regex.Replace(WebUtility.HtmlDecode(text).Replace(' ', ' '), @"\s+", " ").Trim();
}
