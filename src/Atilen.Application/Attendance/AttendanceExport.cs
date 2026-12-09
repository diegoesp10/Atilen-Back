using System.ComponentModel;
using System.Globalization;
using FluentValidation;
using FluentValidation.Results;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common.Spreadsheets;
using Atilen.Domain.Common;

namespace Atilen.Application.Attendance;

[Description("Csv: hoja para Excel en español (punto y coma, coma decimal), una línea por tipo de entrada. Xlsx: libro de Excel con las hojas Resumen, Partidos y Entradas.")]
public enum AttendanceExportFormat
{
    Csv,
    Xlsx,
}

public static class AttendanceExportFormats
{
    // Como llega en la dirección: csv (o nada, lo de siempre) o xlsx.
    public static AttendanceExportFormat Parse(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        null or "" or "csv" => AttendanceExportFormat.Csv,
        "xlsx" => AttendanceExportFormat.Xlsx,
        _ => throw new ValidationException([new ValidationFailure("format", "El formato es xlsx (Excel) o csv.")]),
    };
}

public sealed record AttendanceExportDto(string FileName, string ContentType, byte[] Content);

// Sin MatchIds, toda la temporada (o la del equipo TeamId); con ellos, solo esos partidos (uno o varios), de los que tengan
// taquilla apuntada.
public sealed record ExportClubAttendanceQuery(Guid? TeamId, IReadOnlyList<Guid>? MatchIds = null, AttendanceExportFormat Format = AttendanceExportFormat.Csv)
    : IQuery<AttendanceExportDto>;

// Solo los partidos en casa con taquilla (abierta en directo o apuntada a mano), del más antiguo al más reciente.
internal sealed class ExportClubAttendanceHandler(
    GetClubAttendanceHandler attendance,
    TimeProvider clock) : IQueryHandler<ExportClubAttendanceQuery, AttendanceExportDto>
{
    // Más partidos que estos de una vez no caben en una temporada: el resto se ignora.
    public const int MaxMatches = 200;

    public async Task<AttendanceExportDto> Handle(ExportClubAttendanceQuery query, CancellationToken cancellationToken)
    {
        var data = await attendance.Handle(new GetClubAttendanceQuery(query.TeamId), cancellationToken);
        var chosen = query.MatchIds is { Count: > 0 } ids ? ids.Take(MaxMatches).ToHashSet() : null;
        var rows = data.Matches
            .Where(r => r.Recorded && (chosen is null || chosen.Contains(r.MatchId)))
            .OrderBy(r => r.Match.KickoffAt)
            .ToList();

        var name = AttendanceExportNames.FileName(data, query.TeamId, chosen is null ? null : rows);
        var export = new AttendanceExportSheets(data, query.TeamId, rows, SpainTime.Local(clock.GetUtcNow()).DateTime);
        return query.Format == AttendanceExportFormat.Xlsx
            ? new AttendanceExportDto(name + ".xlsx", XlsxWriter.ContentType, XlsxWriter.Write(export.Workbook()))
            : new AttendanceExportDto(name + ".csv", CsvWriter.ContentType, CsvWriter.Write(export.Detail()));
    }
}

internal static class AttendanceExportNames
{
    private static readonly CultureInfo Spanish = CultureInfo.GetCultureInfo("es-ES");

    // Un partido: «Taquilla Local - Visitante dd-mm-aaaa» (uno propio sin rival, por su nombre); varios: la temporada con
    // cuántos; toda: la temporada. Sin la extensión, que la pone el formato.
    public static string FileName(ClubAttendanceDto data, Guid? teamId, IReadOnlyList<MatchAttendanceDto>? chosen)
    {
        if (chosen is [var one])
            return Safe($"Taquilla {Fixture(one)} {SpainTime.Local(one.Match.KickoffAt).ToString("dd-MM-yyyy", Spanish)}");
        var season = (data.SeasonLabel ?? "temporada").Replace('/', '-');
        var team = TeamName(data, teamId);
        var count = chosen is null ? "" : $" ({chosen.Count} {(chosen.Count == 1 ? "partido" : "partidos")})";
        return Safe($"Taquilla {team ?? "del club"} {season}{count}");
    }

    public static string? TeamName(ClubAttendanceDto data, Guid? teamId) =>
        teamId is { } id ? data.Teams.FirstOrDefault(t => t.TeamId == id)?.TeamName : null;

    // «Local - Visitante»; uno propio sin rival, por su nombre.
    public static string Fixture(MatchAttendanceDto row) =>
        row.Own is { Opponent: null } own ? own.Title ?? row.Match.AwayTeam.Name : $"{row.Match.HomeTeam.Name} - {row.Match.AwayTeam.Name}";

    // Lo que Windows, macOS o Linux no admiten en el nombre de un archivo (los nombres de los equipos llevan de todo).
    private static string Safe(string name) => string.Concat(name.Select(c => char.IsControl(c) || InvalidNameChars.Contains(c) ? '-' : c));

    private const string InvalidNameChars = """\/:*?"<>|""";
}

// Lo que lleva cada formato. El CSV, una tabla con una línea por tipo de entrada de cada partido y los totales al final,
// como siempre. El libro de Excel: «Resumen» (las cifras de lo exportado, por equipo si hay varios y por tipo de entrada),
// «Partidos» (uno por línea, con sus cifras y totales) y «Entradas» (cada tipo de entrada de cada partido).
internal sealed class AttendanceExportSheets(ClubAttendanceDto data, Guid? teamId, IReadOnlyList<MatchAttendanceDto> rows, DateTime exportedAt)
{
    private static readonly CultureInfo Spanish = CultureInfo.GetCultureInfo("es-ES");

    private readonly Dictionary<Guid, ClubAttendanceTeamDto> _teams = data.Teams.ToDictionary(t => t.TeamId);

    // Varios equipos en lo exportado: cada línea dice de cuál es.
    private bool ManyTeams => rows.Select(r => r.TeamId).Distinct().Count() > 1;

    private static DateTime Kickoff(MatchAttendanceDto row) => SpainTime.Local(row.Match.KickoffAt).DateTime;

    private static decimal Euros(long cents) => cents / 100m;

    private static string Result(MatchAttendanceDto row) =>
        row.Match.HomeGoals is { } home && row.Match.AwayGoals is { } away ? $"{home}-{away}" : string.Empty;

    private static string Matches(int count) => $"{count.ToString("N0", Spanish)} {(count == 1 ? "partido" : "partidos")}";

    // La liga del equipo o, en uno propio, su tipo (amistoso, copa, torneo u otro).
    private string Competition(MatchAttendanceDto row) =>
        row.Own is { } own ? OwnMatchLabels.Kind(own.Kind) : _teams.GetValueOrDefault(row.TeamId)?.CompetitionName ?? string.Empty;

    // «Jornada 7» en la liga; en uno propio, su nombre (la ronda, el torneo...).
    private static string Round(MatchAttendanceDto row) =>
        row.Own is { } own ? own.Title ?? string.Empty : row.Match.Matchday > 0 ? $"Jornada {row.Match.Matchday}" : string.Empty;

    public SheetTable Detail()
    {
        var columns = new SheetColumn[]
        {
            new("Fecha", CellKind.DateTime), new("Jornada o tipo"), new("Equipo"), new("Local"), new("Visitante"), new("Resultado"),
            new("Asistentes", CellKind.Integer), new("Sin entrada", CellKind.Integer), new("Tipo de entrada"), new("Precio (€)", CellKind.Money),
            new("Vendidas", CellKind.Integer), new("Importe (€)", CellKind.Money), new("Notas"),
        };
        var lines = new List<IReadOnlyList<object?>>();
        foreach (var row in rows)
        {
            object?[] common =
            [
                Kickoff(row),
                row.Own is { } own ? OwnMatchLabels.KindAndTitle(own) : row.Match.Matchday > 0 ? row.Match.Matchday : null,
                row.TeamName,
                row.Match.HomeTeam.Name,
                row.Own is { Opponent: null } ? null : row.Match.AwayTeam.Name,
                Result(row),
                row.Spectators ?? 0,
                row.FreeEntries,
            ];
            if (row.Tickets.Count == 0)
                lines.Add([.. common, null, null, null, null, row.Notes]);
            foreach (var ticket in row.Tickets)
                lines.Add([.. common, ticket.Name, Euros(ticket.PriceCents), ticket.Sold, Euros(ticket.AmountCents), row.Notes]);
        }
        // Un partido con varios tipos de entrada sale en varias líneas: sus personas se cuentan una vez.
        object?[] totals =
        [
            "Total", null, null, null, null, Matches(rows.Count), rows.Sum(r => r.Spectators ?? 0), rows.Sum(r => r.FreeEntries),
            null, null, rows.Sum(r => r.TicketsSold), Euros(rows.Sum(r => r.RevenueCents)), null,
        ];
        return new SheetTable(columns, lines, totals);
    }

    public IReadOnlyList<Sheet> Workbook() => [Summary(), MatchesSheet(), TicketsSheet()];

    private string Title => $"Taquilla de {AttendanceExportNames.TeamName(data, teamId) ?? "todo el club"}";

    private string Subtitle(string what) =>
        $"Temporada {data.SeasonLabel ?? "actual"} · {what} · exportada el {exportedAt.ToString("dd/MM/yyyy 'a las' HH:mm", Spanish)}";

    private Sheet Summary()
    {
        var people = rows.Sum(r => r.Spectators ?? 0);
        var revenue = rows.Sum(r => r.RevenueCents);
        var tickets = rows.Sum(r => r.TicketsSold);
        var average = (long value) => rows.Count == 0 ? 0 : (decimal)value / rows.Count;
        var best = rows.OrderByDescending(r => r.Spectators ?? 0).ThenByDescending(r => r.RevenueCents).FirstOrDefault();

        var figures = new SheetTable(
            [new("Cifra", Width: 34), new("Valor", CellKind.Integer, 18)],
            [
                ["Partidos con taquilla", rows.Count],
                ["Personas", people],
                ["Personas por partido (media)", Math.Round(average(people), 0)],
                ["Con entrada", tickets],
                ["Sin entrada (socios, invitados...)", rows.Sum(r => r.FreeEntries)],
                ["Recaudación", new SheetCell(Euros(revenue), CellKind.Money)],
                ["Recaudación por partido (media)", new SheetCell(Math.Round(Euros(revenue) / Math.Max(rows.Count, 1), 2), CellKind.Money)],
                ["Precio medio por entrada", new SheetCell(tickets == 0 ? 0m : Math.Round(Euros(revenue) / tickets, 2), CellKind.Money)],
                ["Partido con más público", best is null ? null : new SheetCell($"{AttendanceExportNames.Fixture(best)} ({Kickoff(best).ToString("dd/MM/yyyy", Spanish)}): {(best.Spectators ?? 0).ToString("N0", Spanish)} personas", CellKind.Text)],
            ],
            Caption: "Cifras",
            Filter: false);

        var tables = new List<SheetTable> { figures };
        if (ManyTeams)
            tables.Add(new SheetTable(
                [
                    new("Equipo", Width: 34), new("Liga", Width: 18), new("Partidos", CellKind.Integer, 12), new("Personas", CellKind.Integer, 12),
                    new("Por partido", CellKind.Integer, 12), new("Entradas", CellKind.Integer, 12), new("Recaudación", CellKind.Money, 14),
                ],
                rows.GroupBy(r => r.TeamId)
                    .Select(g => (IReadOnlyList<object?>)
                    [
                        g.First().TeamName,
                        _teams.GetValueOrDefault(g.Key)?.CompetitionName,
                        g.Count(),
                        g.Sum(r => r.Spectators ?? 0),
                        (long)Math.Round((decimal)g.Sum(r => r.Spectators ?? 0) / g.Count()),
                        g.Sum(r => r.TicketsSold),
                        Euros(g.Sum(r => r.RevenueCents)),
                    ])
                    .ToList(),
                ["Total", null, SheetSum.Instance, SheetSum.Instance, null, SheetSum.Instance, SheetSum.Instance],
                Caption: "Por equipo",
                Filter: false));

        // El mismo tipo con el mismo precio, junto en todos los partidos.
        var byTicket = rows
            .SelectMany(r => r.Tickets)
            .GroupBy(t => (Name: t.Name.Trim(), t.PriceCents), new TicketKey())
            .OrderByDescending(g => g.Sum(t => t.AmountCents))
            .Select(g => (IReadOnlyList<object?>)[g.Key.Name, Euros(g.Key.PriceCents), g.Sum(t => t.Sold), Euros(g.Sum(t => t.AmountCents))])
            .ToList();
        if (byTicket.Count > 0)
            tables.Add(new SheetTable(
                [new("Tipo de entrada", Width: 34), new("Precio", CellKind.Money, 18), new("Vendidas", CellKind.Integer, 12), new("Importe", CellKind.Money, 12)],
                byTicket,
                ["Total", null, SheetSum.Instance, SheetSum.Instance],
                Caption: "Por tipo de entrada",
                Filter: false));

        return new Sheet("Resumen", tables, Title, Subtitle(Matches(rows.Count)));
    }

    private Sheet MatchesSheet()
    {
        var many = ManyTeams;
        var columns = new List<SheetColumn> { new("Fecha", CellKind.DateTime, 17) };
        if (many) columns.Add(new("Equipo", Width: 26));
        columns.AddRange(
        [
            new("Competición", Width: 22), new("Jornada o ronda", Width: 22), new("Local", Width: 26), new("Visitante", Width: 26),
            new("Resultado", Width: 10), new("Personas", CellKind.Integer, 11), new("Con entrada", CellKind.Integer, 12),
            new("Sin entrada", CellKind.Integer, 12), new("Recaudación", CellKind.Money, 14), new("Precio medio", CellKind.Money, 13),
            new("Notas", Width: 40),
        ]);

        var lines = rows.Select(row =>
        {
            var cells = new List<object?> { Kickoff(row) };
            if (many) cells.Add(row.TeamName);
            cells.AddRange(
            [
                Competition(row), Round(row), row.Match.HomeTeam.Name, row.Own is { Opponent: null } ? null : row.Match.AwayTeam.Name,
                Result(row), row.Spectators ?? 0, row.TicketsSold, row.FreeEntries, Euros(row.RevenueCents),
                row.TicketsSold == 0 ? null : Math.Round(Euros(row.RevenueCents) / row.TicketsSold, 2), row.Notes,
            ]);
            return (IReadOnlyList<object?>)cells;
        }).ToList();

        var totals = new List<object?> { $"Total · {Matches(rows.Count)}" };
        if (many) totals.Add(null);
        var tickets = rows.Sum(r => r.TicketsSold);
        totals.AddRange(
        [
            null, null, null, null, null, SheetSum.Instance, SheetSum.Instance, SheetSum.Instance, SheetSum.Instance,
            tickets == 0 ? null : Math.Round(Euros(rows.Sum(r => r.RevenueCents)) / tickets, 2), null,
        ]);

        return new Sheet("Partidos", [new SheetTable(columns, lines, totals)], Title, Subtitle("un partido por línea"));
    }

    private Sheet TicketsSheet()
    {
        var many = ManyTeams;
        var columns = new List<SheetColumn> { new("Fecha", CellKind.DateTime, 17) };
        if (many) columns.Add(new("Equipo", Width: 26));
        columns.AddRange(
        [
            new("Partido", Width: 40), new("Tipo de entrada", Width: 24), new("Precio", CellKind.Money, 12),
            new("Vendidas", CellKind.Integer, 11), new("Importe", CellKind.Money, 14),
        ]);

        var lines = rows.SelectMany(row => row.Tickets.Select(ticket =>
        {
            var cells = new List<object?> { Kickoff(row) };
            if (many) cells.Add(row.TeamName);
            cells.AddRange([AttendanceExportNames.Fixture(row), ticket.Name, Euros(ticket.PriceCents), ticket.Sold, Euros(ticket.AmountCents)]);
            return (IReadOnlyList<object?>)cells;
        })).ToList();

        var totals = new List<object?> { "Total" };
        if (many) totals.Add(null);
        totals.AddRange([null, null, null, SheetSum.Instance, SheetSum.Instance]);

        return new Sheet("Entradas", [new SheetTable(columns, lines, totals)], Title, Subtitle("cada tipo de entrada de cada partido"));
    }

    // «General» y «general » con el mismo precio son el mismo tipo.
    private sealed class TicketKey : IEqualityComparer<(string Name, int PriceCents)>
    {
        public bool Equals((string Name, int PriceCents) x, (string Name, int PriceCents) y) =>
            x.PriceCents == y.PriceCents && StringComparer.OrdinalIgnoreCase.Equals(x.Name, y.Name);

        public int GetHashCode((string Name, int PriceCents) key) =>
            HashCode.Combine(StringComparer.OrdinalIgnoreCase.GetHashCode(key.Name), key.PriceCents);
    }
}
