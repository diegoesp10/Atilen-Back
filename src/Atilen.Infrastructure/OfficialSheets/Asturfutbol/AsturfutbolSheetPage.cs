using System.Text.RegularExpressions;
using AngleSharp.Dom;
using Atilen.Domain.Common;
using Atilen.Domain.OfficialSheets;
using Atilen.Domain.Referees;

namespace Atilen.Infrastructure.OfficialSheets.Asturfutbol;

internal static partial class AsturfutbolPages
{
    // ------------------------------------------------------------------ acta

    [GeneratedRegex(@"\((?<min>\d{1,3})'(?:\s*\+\s*(?<extra>\d{1,2}))?\)")]
    private static partial Regex MinutePattern();

    public static OfficialSheetData? ParseSheet(string html, int matchLength)
    {
        var document = Parser.ParseDocument(html);

        var teamNames = document.QuerySelectorAll(".font_widgetL, .font_widgetV").Select(e => Clean(e.TextContent)).Where(t => t.Length > 0).ToList();
        if (teamNames.Count < 2) return null;

        var home = teamNames[0];
        var away = teamNames[1];

        var officials = ReadOfficials(document);
        var referee = officials.FirstOrDefault(o => o.Role == OfficialRole.Referee)?.Name;

        // Un bloque .dashboard-stat por equipo (su título es el nombre del equipo) con titulares, suplentes,
        // sustituciones y tarjetas; otro bloque "Goles" común.
        var blocks = document.QuerySelectorAll(".dashboard-stat").ToList();
        var homeBlock = blocks.FirstOrDefault(b => Title(b) == home);
        var awayBlock = blocks.LastOrDefault(b => Title(b) == away);
        var goalsBlock = blocks.FirstOrDefault(b => Title(b).Equals("Goles", StringComparison.OrdinalIgnoreCase));

        var lines = new List<SheetLineBuilder>();
        var events = new List<OfficialEventData>();
        var staff = new List<OfficialStaffData>();

        if (homeBlock is not null) ReadTeam(homeBlock, MatchSide.Home, lines, events, staff, matchLength);
        if (awayBlock is not null && !ReferenceEquals(awayBlock, homeBlock)) ReadTeam(awayBlock, MatchSide.Away, lines, events, staff, matchLength);

        if (goalsBlock is not null) ReadGoals(goalsBlock, lines, events);

        var ordered = events.OrderBy(e => e.Minute).ThenBy(e => e.ExtraMinute ?? 0).ToList();

        return new OfficialSheetData(
            referee, home, away,
            ScoreOf(lines, MatchSide.Home), ScoreOf(lines, MatchSide.Away),
            lines.Select(l => l.Build()).ToList(),
            ordered,
            officials,
            staff);
    }

    // Equipo arbitral: un <h5> por persona con su función en <strong> («Árbitro», «Árbitro Asistente» dos veces y, si lo
    // hay, «Cuarto Árbitro») y el nombre detrás, en «Apellidos, Nombre».
    public static IReadOnlyList<MatchOfficialData> ReadOfficials(IDocument document)
    {
        var officials = new List<MatchOfficialData>();
        var assistants = 0;
        foreach (var heading in document.QuerySelectorAll("h5"))
        {
            var label = Clean(heading.QuerySelector("strong")?.TextContent ?? string.Empty);
            if (!label.Contains("rbitro", StringComparison.OrdinalIgnoreCase)) continue;
            var name = Clean(heading.TextContent);
            name = Clean(name.StartsWith(label, StringComparison.Ordinal) ? name[label.Length..] : name);
            if (name.Length == 0) continue;

            OfficialRole? role = label.Contains("asistente", StringComparison.OrdinalIgnoreCase)
                ? ++assistants switch { 1 => OfficialRole.AssistantReferee1, 2 => OfficialRole.AssistantReferee2, _ => null }
                : label.Contains("cuarto", StringComparison.OrdinalIgnoreCase) || label.StartsWith('4') ? OfficialRole.FourthOfficial
                : OfficialRole.Referee;
            if (role is { } r && officials.All(o => o.Role != r)) officials.Add(new MatchOfficialData(r, name));
        }
        return officials;
    }

    private static int? ScoreOf(List<SheetLineBuilder> lines, MatchSide side)
    {
        if (lines.Count == 0) return null;
        return lines.Where(l => l.Side == side).Sum(l => l.Goals + l.PenaltyGoals) + lines.Where(l => l.Side != side).Sum(l => l.OwnGoals);
    }

    private static string Title(IElement block) => Clean(block.QuerySelector(".number")?.TextContent ?? string.Empty);

    private static void ReadTeam(
        IElement block, MatchSide side, List<SheetLineBuilder> lines, List<OfficialEventData> events, List<OfficialStaffData> staff, int matchLength)
    {
        // Las tarjetas de quien no está en la alineación: son del cuerpo técnico (van en la misma lista).
        var staffCards = new List<(string Name, OfficialEventType Type)>();
        var staffFrom = staff.Count;

        // Titulares y suplentes: tabla que sigue a cada cabecera <h5><strong>Titulares</strong></h5>.
        foreach (var header in block.QuerySelectorAll("h5, h4"))
        {
            var title = Clean(header.TextContent);
            if (header.TagName == "H4" && NameNormalizer.Normalize(title) == "cuerpo tecnico")
            {
                ReadStaff(header, side, staff);
                continue;
            }

            var table = NextTable(header);
            if (table is null) continue;

            if (title.Equals("Titulares", StringComparison.OrdinalIgnoreCase) || title.Equals("Suplentes", StringComparison.OrdinalIgnoreCase))
            {
                var started = title.Equals("Titulares", StringComparison.OrdinalIgnoreCase);
                foreach (var row in table.QuerySelectorAll("tr"))
                {
                    var cells = row.QuerySelectorAll("td").Select(c => Clean(c.TextContent)).Where(t => t.Length > 0).ToList();
                    if (cells.Count == 0) continue;

                    var (shirt, name) = SplitShirt(cells);
                    if (name.Length == 0) continue;

                    lines.Add(new SheetLineBuilder(side, shirt, name, started, matchLength));
                }
            }
            else if (title.Equals("Sustituciones", StringComparison.OrdinalIgnoreCase))
            {
                // Cada sustitución es una tabla: fila 1 entra (flecha verde), fila 2 sale con el minuto.
                foreach (var subTable in TablesAfter(header))
                {
                    var rows = subTable.QuerySelectorAll("tr").ToList();
                    if (rows.Count < 2) continue;

                    var inRow = rows.FirstOrDefault(r => r.QuerySelector(".fa-arrow-left") is not null) ?? rows[0];
                    var outRow = rows.FirstOrDefault(r => r.QuerySelector(".fa-arrow-right") is not null) ?? rows[1];

                    var (inShirt, inName) = SplitShirt(Cells(inRow));
                    var (outShirt, outText) = SplitShirt(Cells(outRow));
                    var (minute, extra, outName) = SplitMinute(outText);
                    if (minute is null) (minute, extra, inName) = SplitMinute(inName);
                    if (minute is null) continue;

                    Find(lines, side, inShirt, inName)?.EnterAt(minute.Value);
                    Find(lines, side, outShirt, outName)?.LeaveAt(minute.Value);

                    events.Add(new OfficialEventData(side, OfficialEventType.Substitution, minute.Value, extra, inName, outName));
                }
            }
            else if (title.Equals("Tarjetas", StringComparison.OrdinalIgnoreCase))
            {
                foreach (var row in table.QuerySelectorAll("tr"))
                {
                    var image = row.QuerySelector("img")?.GetAttribute("src") ?? string.Empty;
                    var text = Clean(string.Join(' ', row.QuerySelectorAll("td").Select(c => c.TextContent)));
                    var (minute, extra, name) = SplitMinute(text);
                    if (image.Length == 0 || name.Length == 0) continue;

                    var type = image.Contains("roja", StringComparison.OrdinalIgnoreCase) ? OfficialEventType.RedCard
                        : image.Contains("dobl", StringComparison.OrdinalIgnoreCase) ? OfficialEventType.SecondYellow
                        : OfficialEventType.YellowCard;

                    var line = Find(lines, side, null, name);
                    if (line is not null)
                    {
                        if (type == OfficialEventType.YellowCard) line.Yellow(minute);
                        else line.Red(minute);
                    }
                    else
                    {
                        staffCards.Add((name, type));
                    }

                    // Sin minuto no se sabe cuándo fue: cuenta en la línea del jugador pero no entra en la cronología.
                    if (minute is not null) events.Add(new OfficialEventData(side, type, minute.Value, extra, name, null));
                }
            }
        }

        foreach (var (name, type) in staffCards)
            CardStaff(staff, staffFrom, name, type);
    }

    // La tarjeta va a la primera vez que figura esa persona en el cuerpo técnico de su equipo (quien está en dos funciones
    // sale dos veces). Con dos amarillas, expulsado, como un jugador.
    private static void CardStaff(List<OfficialStaffData> staff, int from, string name, OfficialEventType type)
    {
        var normalized = NameNormalizer.Normalize(name.Replace(',', ' '));
        var index = staff.FindIndex(from, s => NameNormalizer.Normalize(s.FullName.Replace(',', ' ')) == normalized);
        if (index < 0)
        {
            var person = NameNormalizer.Normalize(PersonName.FromSheet(name));
            index = staff.FindIndex(from, s => PersonName.SamePerson(NameNormalizer.Normalize(PersonName.FromSheet(s.FullName)), person));
        }
        if (index < 0) return;

        var member = staff[index];
        staff[index] = type switch
        {
            OfficialEventType.YellowCard => member with
            {
                YellowCards = Math.Min(2, member.YellowCards + 1),
                RedCard = member.RedCard || member.YellowCards + 1 >= 2,
            },
            OfficialEventType.SecondYellow => member with { YellowCards = 2, RedCard = true },
            _ => member with { RedCard = true },
        };
    }

    // «Cuerpo Técnico»: un <h5> por persona detrás de la cabecera, con la función en <strong> («Entrenador:», «2ºEntrenador:»,
    // «DEL. Campo:») y el nombre en la última celda de su tabla. Quien figura en dos funciones (delegado de campo y de
    // equipo) sale dos veces, como en el acta.
    private static void ReadStaff(IElement header, MatchSide side, List<OfficialStaffData> staff)
    {
        for (var sibling = header.NextElementSibling; sibling is not null; sibling = sibling.NextElementSibling)
        {
            if (sibling.TagName == "H4") break;
            if (sibling.TagName != "H5") continue;

            var role = Clean(sibling.QuerySelector("strong")?.TextContent ?? string.Empty).TrimEnd(':').Trim();
            var name = sibling.QuerySelectorAll("td").Select(c => Clean(c.TextContent)).LastOrDefault(t => t.Any(char.IsLetter)) ?? string.Empty;
            if (name.Length == 0) continue;
            staff.Add(new OfficialStaffData(side, role, name));
        }
    }

    private static void ReadGoals(IElement block, List<SheetLineBuilder> lines, List<OfficialEventData> events)
    {
        foreach (var row in block.QuerySelectorAll("table tr"))
        {
            var cells = row.QuerySelectorAll("td").ToList();
            if (cells.Count < 2) continue;

            var kind = (cells[0].QuerySelector("a[title]")?.GetAttribute("title") ?? string.Empty).ToLowerInvariant();
            var type = kind.Contains("penalti") ? OfficialEventType.PenaltyGoal
                : kind.Contains("propia") ? OfficialEventType.OwnGoal
                : OfficialEventType.Goal;

            var (minute, extra, name) = SplitMinute(Clean(cells[1].TextContent));
            if (minute is null || name.Length == 0) continue;

            var scorer = Find(lines, null, null, name);
            var side = scorer?.Side ?? MatchSide.Home;

            if (scorer is not null)
            {
                if (type == OfficialEventType.Goal) scorer.Goals++;
                else if (type == OfficialEventType.PenaltyGoal) scorer.PenaltyGoals++;
                else scorer.OwnGoals++;
            }

            events.Add(new OfficialEventData(side, type, minute.Value, extra, name, null));
        }
    }
}
