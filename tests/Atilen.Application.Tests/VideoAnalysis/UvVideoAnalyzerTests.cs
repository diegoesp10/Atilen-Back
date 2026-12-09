using System.Text.Json;
using Atilen.Application.Abstractions.Videos;
using Atilen.Application.Videos.Analysis;
using Atilen.Domain.OfficialSheets;
using Atilen.Domain.Videos;
using Atilen.Infrastructure.Videos;

namespace Atilen.Application.Tests.VideoAnalysis;

public class UvVideoAnalyzerTests
{
    [Fact]
    public void The_analyzer_is_launched_with_uv_from_its_folder_with_teams_pitch_and_progress()
    {
        var request = new VideoAnalysisRequest(Guid.NewGuid(), "CD Vallobín vs Real Titánico", @"C:\videos\clave.mp4", @"C:\videos\analysis\abc", "CD Vallobín", "Real Titánico, S.A.D.", 98.5m, 62m);

        var args = UvVideoAnalyzer.Arguments(@"C:\videos\clave.mp4", @"C:\videos\analysis\abc", request, new AnalysisWorkerOptions()).ToList();

        // --frozen: nunca se resuelve ni se reinstala nada (torch) a mitad de un análisis.
        Assert.Equal(["run", "--frozen", "tt-analisis", "analizar", @"C:\videos\clave.mp4"], args.Take(5));
        Assert.Equal(@"C:\videos\analysis\abc", args[args.IndexOf("--salida") + 1]);
        Assert.Equal("CD Vallobín,Real Titánico  S.A.D.", args[args.IndexOf("--equipos") + 1]);
        Assert.Equal("98.5x62", args[args.IndexOf("--campo") + 1]);
        Assert.Equal("movil", args[args.IndexOf("--camara") + 1]);
        Assert.Contains("--sin-clips", args);
        Assert.Contains("--progreso", args);
        Assert.Contains("--exigir-gpu", args);
        Assert.DoesNotContain("--segmento", args);
    }

    [Fact]
    public void Without_pitch_measures_the_analyzer_uses_its_own_and_a_segment_can_be_set_for_testing()
    {
        var request = new VideoAnalysisRequest(Guid.NewGuid(), "A vs B", "v.mp4", "out", "A", "B", null, null);

        var args = UvVideoAnalyzer.Arguments("v.mp4", "out", request, new AnalysisWorkerOptions { Segment = " 20:00-25:00 ", RequireGpu = false, Camera = "fija" }).ToList();

        Assert.DoesNotContain("--campo", args);
        Assert.DoesNotContain("--exigir-gpu", args);
        Assert.Equal("20:00-25:00", args[args.IndexOf("--segmento") + 1]);
        Assert.Equal("fija", args[args.IndexOf("--camara") + 1]);
        Assert.DoesNotContain("--plantillas", args);
    }

    [Fact]
    public void With_the_official_sheet_the_analyzer_gets_who_played_with_their_shirt_numbers_and_minutes()
    {
        var sheet = OfficialMatchSheet.Create(Guid.NewGuid(), "test", "1", null, DateTimeOffset.UtcNow);
        sheet.Apply(new OfficialSheetData(null, "CD Vallobín", "Real Titánico", 0, 1,
        [
            new(MatchSide.Home, 18, "PÉREZ, ÁLVARO", true, 0, 24, 24, 0, 0, 0, 0, false),
            new(MatchSide.Home, 15, "NÚÑEZ, LUIS", false, 24, null, 66, 0, 0, 0, 0, false),
            new(MatchSide.Home, 16, "SIN JUGAR", false, null, null, 0, 0, 0, 0, 0, false),
            new(MatchSide.Home, null, "SIN DORSAL", true, 0, null, 90, 0, 0, 0, 0, false),
            new(MatchSide.Away, 9, "GARCÍA, JUAN", true, 0, null, 90, 0, 0, 0, 0, false),
        ], []), DateTimeOffset.UtcNow);

        var roster = VideoAnalysisProcessor.Roster(sheet, VideoPart.SecondHalf)!;
        Assert.Equal((VideoPart.SecondHalf, 45), (roster.Part, roster.HalfMinutes));
        Assert.Equal([(MatchSide.Home, 15, false, (int?)24, (int?)null), (MatchSide.Home, 18, true, null, 24), (MatchSide.Away, 9, true, null, null)],
            roster.Teams.SelectMany(t => t.Players.Select(p => (t.Side, p.ShirtNumber, p.Started, p.MinuteIn, p.MinuteOut))));
        Assert.Null(VideoAnalysisProcessor.Roster(null, VideoPart.Full));

        var request = new VideoAnalysisRequest(Guid.NewGuid(), "A vs B", "v.mp4", "out", "A", "B", null, null, roster);
        var args = UvVideoAnalyzer.Arguments("v.mp4", "out", request, new AnalysisWorkerOptions()).ToList();
        Assert.Equal(Path.Combine("out", UvVideoAnalyzer.RosterFile), args[args.IndexOf("--plantillas") + 1]);

        using var json = JsonDocument.Parse(UvVideoAnalyzer.RosterJson(roster));
        Assert.Equal("segunda", json.RootElement.GetProperty("parte").GetString());
        var home = json.RootElement.GetProperty("equipos")[0];
        Assert.Equal(("local", "CD Vallobín"), (home.GetProperty("lado").GetString(), home.GetProperty("nombre").GetString()));
        var sub = home.GetProperty("jugadores")[0];
        Assert.Equal((15, "NÚÑEZ, LUIS", false, 24), (sub.GetProperty("dorsal").GetInt32(), sub.GetProperty("nombre").GetString(), sub.GetProperty("titular").GetBoolean(), sub.GetProperty("entra").GetInt32()));
    }

    [Fact]
    public void With_the_closed_sheet_the_analyzer_also_gets_the_score_and_the_minute_of_each_goal()
    {
        static OfficialMatchSheet Sheet(bool closed)
        {
            var sheet = OfficialMatchSheet.Create(Guid.NewGuid(), "test", "1", null, DateTimeOffset.UtcNow);
            sheet.Apply(new OfficialSheetData(null, "CD Vallobín", "Real Titánico", 1, 2,
            [
                new(MatchSide.Home, 9, "FERNÁNDEZ, PELAYO", true, 0, null, 90, 1, 0, 1, 0, false),
                new(MatchSide.Away, 7, "GARCÍA, JUAN", true, 0, null, 90, 0, 1, 0, 0, false),
            ],
            [
                new(MatchSide.Home, OfficialEventType.Goal, 30, null, "FERNÁNDEZ, PELAYO", null),
                new(MatchSide.Home, OfficialEventType.OwnGoal, 45, 2, "FERNÁNDEZ, PELAYO", null),
                new(MatchSide.Away, OfficialEventType.YellowCard, 60, null, "GARCÍA, JUAN", null),
                new(MatchSide.Away, OfficialEventType.PenaltyGoal, 88, null, "GARCÍA, JUAN", null),
            ]), DateTimeOffset.UtcNow, closed);
            return sheet;
        }

        var roster = VideoAnalysisProcessor.Roster(Sheet(closed: true), VideoPart.Full)!;
        Assert.Equal(new VideoAnalysisScore(1, 2), roster.Score);
        // El de propia puerta sube al otro lado, y el descuento va aparte para que el 45+2 siga en la primera parte.
        Assert.Equal([new VideoAnalysisGoal(MatchSide.Home, 30), new VideoAnalysisGoal(MatchSide.Away, 45, 2), new VideoAnalysisGoal(MatchSide.Away, 88)], roster.Goals!);
        Assert.Equal([1, 1], roster.Teams.Select(t => t.Players.Single().Goals));

        using var json = JsonDocument.Parse(UvVideoAnalyzer.RosterJson(roster));
        var score = json.RootElement.GetProperty("resultado");
        Assert.Equal((1, 2), (score.GetProperty("local").GetInt32(), score.GetProperty("visitante").GetInt32()));
        var own = json.RootElement.GetProperty("goles")[1];
        Assert.Equal(("visitante", 45, 2), (own.GetProperty("lado").GetString(), own.GetProperty("minuto").GetInt32(), own.GetProperty("descuento").GetInt32()));
        Assert.Equal(1, json.RootElement.GetProperty("equipos")[0].GetProperty("jugadores")[0].GetProperty("goles").GetInt32());

        // La provisional (sin cerrar) ya trae las alineaciones, pero no el marcador: ni resultado ni goles.
        var provisional = VideoAnalysisProcessor.Roster(Sheet(closed: false), VideoPart.Full)!;
        Assert.Null(provisional.Score);
        using var withoutScore = JsonDocument.Parse(UvVideoAnalyzer.RosterJson(provisional));
        Assert.Equal(JsonValueKind.Null, withoutScore.RootElement.GetProperty("resultado").ValueKind);
        Assert.Equal(0, withoutScore.RootElement.GetProperty("goles").GetArrayLength());
    }

    [Theory]
    [InlineData("##progreso 42", 42)]
    [InlineData("##progreso 100", 100)]
    [InlineData("##progreso 180", 100)]
    [InlineData("##progreso", null)]
    [InlineData("Vídeo: 1920×1080 a 50 fps", null)]
    [InlineData(" ##progreso 3", null)]
    public void Progress_lines_give_the_percentage(string line, int? expected) =>
        Assert.Equal(expected, UvVideoAnalyzer.ProgressPercent(line));

    [Fact]
    public void The_output_folder_gives_proposal_quality_weights_and_the_crop_of_each_player()
    {
        var folder = Directory.CreateTempSubdirectory("tt-analisis-").FullName;
        try
        {
            File.WriteAllText(Path.Combine(folder, "acta-propuesta.json"), VideoAnalysisSamples.Proposal);
            File.WriteAllText(Path.Combine(folder, "analisis.json"), VideoAnalysisSamples.Analysis);
            Directory.CreateDirectory(Path.Combine(folder, "recortes"));
            File.WriteAllBytes(Path.Combine(folder, "recortes", "tracklet-696.jpg"), [0xFF, 0xD8, 0xFF, 0xD9]);
            File.WriteAllBytes(Path.Combine(folder, "recortes", "tracklet-12.jpg"), []);

            var run = UvVideoAnalyzer.ReadRun(folder, "analysis/abc");

            Assert.Equal("analysis/abc", run.OutputPath);
            // Un análisis de antes de que el analizador tuviera nombre: el mismo analizador, con las rutas de sus pesos.
            Assert.Equal(("Ojeador", "0.1.0"), (run.AnalyzerName, run.AnalyzerVersion));
            Assert.Equal("Jugadores: football-player-detection.pt · Balón: afinados/balon.pt · Campo: football-pitch-detection.pt", VideoAnalysisModel.Describe(run.Models));
            Assert.Equal((1500, 19.3m, 67.1m, 300), (run.Frames, run.BallFramesPct, run.CalibratedFramesPct, run.AnalyzedSeconds));
            Assert.Equal((100m, 62m), (run.PitchLengthM, run.PitchWidthM));
            // Solo los recortes que existen y no están vacíos; el JSON se guarda compacto.
            Assert.Equal([696], run.Crops.Keys);
            Assert.DoesNotContain('\n', run.ProposalJson);
            Assert.Equal(3, VideoProposal.Parse(run.ProposalJson).Players.Count);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void An_analyzer_that_ends_without_its_files_is_a_failure()
    {
        var folder = Directory.CreateTempSubdirectory("tt-analisis-").FullName;
        try
        {
            Assert.Throws<VideoAnalysisException>(() => UvVideoAnalyzer.ReadRun(folder, "analysis/abc"));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
