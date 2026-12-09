using System.Text;
using Atilen.Application.Attendance;
using Atilen.Domain.Attendance;

namespace Atilen.Application.Tests.Attendance;

// La exportación de la taquilla: CSV para un Excel en español o Excel con resumen, de un partido, de unos pocos o de
// la temporada.
public class AttendanceExportTests
{
    [Fact]
    public async Task The_export_is_a_spreadsheet_for_a_spanish_excel_with_only_the_home_matches_a_line_per_ticket_and_a_total()
    {
        var f = new AttendanceFixture();
        await f.Record(f.ClubUser).Handle(new(f.Played.Id, 60, [new(null, "General", 500, 120), new(null, "Socios", 300, 50)], "Lluvia; poca gente", null), default);
        await f.Record(f.ClubUser).Handle(new(f.Today.Id, 10, [new(null, "General", 500, 30)], null, null), default);
        f.Attendances.Add(AttendanceFixture.Recorded(f.Club.Id, f.Team.Id, f.Away.Id, 40, f.Clock.GetUtcNow()));

        var export = await f.Export(f.ClubUser).Handle(new(null), default);

        Assert.Equal(Encoding.UTF8.GetPreamble(), export.Content[..3]);
        Assert.Equal("Taquilla del club temporada.csv", export.FileName);
        var lines = Lines(export);
        Assert.Equal("Fecha;Jornada o tipo;Equipo;Local;Visitante;Resultado;Asistentes;Sin entrada;Tipo de entrada;Precio (€);Vendidas;Importe (€);Notas", lines[0]);
        // Del más antiguo al más reciente, una línea por tipo de entrada y sin el de fuera.
        Assert.Equal(3, lines.Count(l => l.Length > 0 && !l.StartsWith("Fecha", StringComparison.Ordinal) && !l.StartsWith("Total", StringComparison.Ordinal)));
        Assert.EndsWith(";2;CD Vallobín;CD Vallobín;Real Titánico;2-1;230;60;General;5,00;120;600,00;\"Lluvia; poca gente\"", lines[1]);
        Assert.EndsWith(";2;CD Vallobín;CD Vallobín;Real Titánico;2-1;230;60;Socios;3,00;50;150,00;\"Lluvia; poca gente\"", lines[2]);
        Assert.EndsWith(";6;CD Vallobín;CD Vallobín;UD Llanera;;40;10;General;5,00;30;150,00;", lines[3]);
        Assert.Equal("Total;;;;;2 partidos;270;70;;;200;900,00;", lines[^1]);

        var ofTeam = await f.Export(f.ClubUser).Handle(new(f.Team.Id), default);
        Assert.Equal("Total;;;;;2 partidos;270;70;;;200;900,00;", Lines(ofTeam)[^1]);
        Assert.Equal("Taquilla CD Vallobín temporada.csv", ofTeam.FileName);
    }

    [Fact]
    public async Task The_export_can_take_one_match_or_a_few_and_names_the_file_after_them()
    {
        var f = new AttendanceFixture();
        await f.Record(f.ClubUser).Handle(new(f.Played.Id, 60, [new(null, "General", 500, 120)], null, null), default);
        await f.Record(f.ClubUser).Handle(new(f.Today.Id, 10, [new(null, "General", 500, 30)], null, null), default);

        var one = await f.Export(f.ClubUser).Handle(new(null, [f.Played.Id]), default);
        Assert.Equal("Taquilla CD Vallobín - Real Titánico 27-11-2026.csv", one.FileName);
        Assert.Equal("Total;;;;;1 partido;180;60;;;120;600,00;", Lines(one)[^1]);

        // Los que no tienen taquilla apuntada (o no son del club) no salen.
        var few = await f.Export(f.ClubUser).Handle(new(null, [f.Played.Id, f.Today.Id, f.Upcoming.Id, f.Foreign.Id]), default);
        Assert.Equal("Taquilla del club temporada (2 partidos).csv", few.FileName);
        Assert.Equal("Total;;;;;2 partidos;220;70;;;150;750,00;", Lines(few)[^1]);

        var all = await f.Export(f.ClubUser).Handle(new(null, []), default);
        Assert.Equal("Taquilla del club temporada.csv", all.FileName);
    }

    [Fact]
    public async Task The_excel_export_has_a_summary_the_matches_and_the_tickets_with_real_numbers_and_totals()
    {
        var f = new AttendanceFixture();
        await f.Record(f.ClubUser).Handle(new(f.Played.Id, 60, [new(null, "General", 500, 120), new(null, "Socios", 300, 50)], "Lluvia", null), default);
        await f.Record(f.ClubUser).Handle(new(f.Today.Id, 10, [new(null, "general", 500, 30)], null, null), default);

        var export = await f.Export(f.ClubUser).Handle(new(null, null, AttendanceExportFormat.Xlsx), default);

        Assert.Equal("Taquilla del club temporada.xlsx", export.FileName);
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", export.ContentType);
        var book = XlsxBook.Read(export.Content);
        Assert.Equal(["Resumen", "Partidos", "Entradas"], book.SheetNames);

        var summary = book.Sheet(1);
        Assert.Contains("Taquilla de todo el club", summary.Texts);
        Assert.Equal("2", summary.ValueRightOf("Partidos con taquilla"));
        Assert.Equal("270", summary.ValueRightOf("Personas"));
        Assert.Equal("900", summary.ValueRightOf("Recaudación"));
        // El mismo tipo y precio se junta aunque se escriba distinto: General 150 vendidas, Socios 50.
        Assert.Equal("150", summary.ValueRightOf("General", skip: 1));
        Assert.DoesNotContain("Por equipo", summary.Texts);

        var matches = book.Sheet(2);
        Assert.Contains("CD Vallobín", matches.Texts);
        Assert.Contains("Real Titánico", matches.Texts);
        Assert.Contains("Jornada 2", matches.Texts);
        Assert.Contains(matches.Formulas, x => x.StartsWith("SUBTOTAL(109,", StringComparison.Ordinal));
        Assert.Contains("<autoFilter", matches.Xml, StringComparison.Ordinal);
        Assert.Contains("state=\"frozen\"", matches.Xml, StringComparison.Ordinal);

        var tickets = book.Sheet(3);
        Assert.Equal(3, tickets.Texts.Count(t => t is "General" or "general" or "Socios"));

        // Con un equipo elegido, el título dice cuál.
        var ofTeam = XlsxBook.Read((await f.Export(f.ClubUser).Handle(new(f.Team.Id, null, AttendanceExportFormat.Xlsx), default)).Content);
        Assert.Contains("Taquilla de CD Vallobín", ofTeam.Sheet(1).Texts);
    }

    [Fact]
    public async Task With_several_teams_the_excel_says_whose_each_match_is_and_sums_them_by_team()
    {
        var f = new AttendanceFixture();
        var filial = f.AddClubTeam("CD Vallobín B", AttendanceFixture.Start.AddDays(1));
        var friendly = await f.CreateOwn(f.ClubUser).Handle(new(filial.Id, OwnMatchKind.Friendly, "UD Llanera", null, AttendanceFixture.Start.AddHours(-20), null), default);
        await f.Record(f.ClubUser).Handle(new(f.Played.Id, 60, [new(null, "General", 500, 120)], null, null), default);
        await f.Record(f.ClubUser).Handle(new(friendly.MatchId, 15, [new(null, "General", 300, 20)], null, null), default);

        var book = XlsxBook.Read((await f.Export(f.ClubUser).Handle(new(null, null, AttendanceExportFormat.Xlsx), default)).Content);

        Assert.Contains("Por equipo", book.Sheet(1).Texts);
        Assert.Contains("CD Vallobín B", book.Sheet(2).Texts);
        Assert.Contains("Amistoso", book.Sheet(2).Texts);
        Assert.Contains("Equipo", book.Sheet(3).Texts);
    }

    [Fact]
    public void The_export_format_is_csv_unless_excel_is_asked_and_anything_else_is_refused()
    {
        Assert.Equal(AttendanceExportFormat.Csv, AttendanceExportFormats.Parse(null));
        Assert.Equal(AttendanceExportFormat.Csv, AttendanceExportFormats.Parse("csv"));
        Assert.Equal(AttendanceExportFormat.Xlsx, AttendanceExportFormats.Parse(" XLSX "));
        Assert.Throws<FluentValidation.ValidationException>(() => AttendanceExportFormats.Parse("pdf"));
    }

    private static List<string> Lines(AttendanceExportDto export) =>
        Encoding.UTF8.GetString(export.Content, 3, export.Content.Length - 3)
            .Split('\n')
            .Select(l => l.TrimEnd('\r'))
            .Where((l, i) => l.Length > 0 || i == 0)
            .ToList();
}
