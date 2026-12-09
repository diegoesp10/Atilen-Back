using Atilen.Application.Abstractions.Videos;
using Atilen.Infrastructure.Videos;

namespace Atilen.Application.Tests.VideoAnalysis;

public class UvVideoAnalyzerOutputTests
{
    [Theory]
    [InlineData("\"version\": 3,")]
    [InlineData("")]
    public void A_proposal_of_an_unknown_version_is_rejected_with_a_clear_message(string version) =>
        WithOutput(VideoAnalysisSamples.Proposal.Replace("\"version\": 1,", version), VideoAnalysisSamples.Analysis, folder =>
        {
            var error = Assert.Throws<VideoAnalysisException>(() => UvVideoAnalyzer.ReadRun(folder, "analysis/abc"));
            Assert.Contains("esta app solo entiende la 1", error.Message);
        });

    [Fact]
    public void A_file_with_nan_is_a_failure_of_the_analysis_and_not_a_passing_one() =>
        WithOutput(VideoAnalysisSamples.Proposal, VideoAnalysisSamples.Analysis.Replace("\"pct_calibrados\": 67.1", "\"pct_calibrados\": NaN"), folder =>
        {
            var error = Assert.Throws<VideoAnalysisException>(() => UvVideoAnalyzer.ReadRun(folder, "analysis/abc"));
            Assert.Contains("analisis.json", error.Message);
        });

    [Fact]
    public void What_was_read_from_the_file_is_kept_and_a_badly_damaged_file_fails()
    {
        WithOutput(VideoAnalysisSamples.Proposal, VideoAnalysisSamples.Analysis.Replace("\"tracklets\": 61", "\"tracklets\": 61, \"pct_leido\": 88.04"), folder =>
            Assert.Equal(88m, UvVideoAnalyzer.ReadRun(folder, "analysis/abc").ReadFramesPct));
        WithOutput(VideoAnalysisSamples.Proposal, VideoAnalysisSamples.Analysis, folder =>
            Assert.Null(UvVideoAnalyzer.ReadRun(folder, "analysis/abc").ReadFramesPct));
        WithOutput(VideoAnalysisSamples.Proposal, VideoAnalysisSamples.Analysis.Replace("\"tracklets\": 61", "\"tracklets\": 61, \"pct_leido\": 31"), folder =>
            Assert.Contains("dañado o cortado", Assert.Throws<VideoAnalysisException>(() => UvVideoAnalyzer.ReadRun(folder, "analysis/abc")).Message));
    }

    [Fact]
    public async Task The_whole_error_output_is_kept_in_a_file_and_the_exit_code_is_returned()
    {
        if (!OperatingSystem.IsWindows()) return;
        var folder = Directory.CreateTempSubdirectory("tt-analisis-").FullName;
        try
        {
            var stderr = Path.Combine(folder, UvVideoAnalyzer.StderrFile);
            var progress = new List<int>();

            var result = await UvVideoAnalyzer.RunAsync("cmd.exe", ["/c", "echo ##progreso 40& echo Traceback: CUDA out of memory 1>&2& exit /b 7"], folder, stderr,
                TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(1), (u, _) => { if (u.Percent is { } p) progress.Add(p); return Task.CompletedTask; }, default);

            Assert.Equal(7, result.ExitCode);
            Assert.Equal([40], progress);
            Assert.Contains("CUDA out of memory", result.StderrTail);
            Assert.Contains("CUDA out of memory", await File.ReadAllTextAsync(stderr));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public async Task An_analyzer_that_stops_writing_is_killed_as_hung()
    {
        if (!OperatingSystem.IsWindows()) return;
        var folder = Directory.CreateTempSubdirectory("tt-analisis-").FullName;
        try
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();

            // Un minuto en silencio, con dos segundos de margen: se mata enseguida.
            var error = await Assert.ThrowsAsync<VideoAnalysisException>(() => UvVideoAnalyzer.RunAsync(
                "cmd.exe", ["/c", "ping -n 60 127.0.0.1 >nul"], folder, Path.Combine(folder, UvVideoAnalyzer.StderrFile),
                TimeSpan.FromMinutes(5), TimeSpan.FromSeconds(2), (_, _) => Task.CompletedTask, default));

            Assert.Contains("sin dar señales", error.Message);
            Assert.True(clock.Elapsed < TimeSpan.FromSeconds(30), $"Tardó {clock.Elapsed}");
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void The_detailed_state_of_the_analyzer_is_read_with_the_names_of_the_app()
    {
        var live = UvVideoAnalyzer.LiveState("""##estado {"etapa":"pasada","porcentaje":54,"pausado":false,"pausa_s":0,"t_video":1834.6,"tramo_inicio_s":1200,"tramo_fin_s":2700,"fotogramas":3170,"fotogramas_total":7500,"jugadores_en_imagen":17,"jugadores_seguidos":42,"balon_pct":61.27,"calibrado_pct":88.04,"fps":9.47,"velocidad":1.89,"resta_s":3355,"colores":["#1E3A8A","#f5f5f5","rojo"]}""");

        Assert.NotNull(live);
        Assert.Equal(("tracking", false, 1835, 1200, 2700), (live.Stage, live.Paused, live.VideoSecond, live.FromSecond, live.ToSecond));
        Assert.Equal((3170, 7500, 17, 42), (live.Frames, live.FramesTotal, live.PlayersOnScreen, live.PlayersTracked));
        Assert.Equal((61.3m, 88m, 9.47m, 1.89m, 3355), (live.BallSeenPct, live.CalibratedPct, live.Fps, live.Speed, live.RemainingSeconds));
        Assert.Equal(["#1E3A8A", "#f5f5f5"], live.Colors);

        var paused = UvVideoAnalyzer.LiveState("""##estado {"etapa":"equipos","pausado":true,"pausa_s":42,"muestras":120,"objetivo":400}""");
        Assert.Equal(("teams", true, 42, 120, 400), (paused!.Stage, paused.Paused, paused.PausedSeconds, paused.TeamSamples, paused.TeamSamplesTarget));

        Assert.Null(UvVideoAnalyzer.LiveState("##estado {roto"));
        Assert.Null(UvVideoAnalyzer.LiveState("##progreso 40"));
        Assert.Equal("Equipos separados: CD Vallobín de azul", UvVideoAnalyzer.LogLine("##hito Equipos separados: CD Vallobín de azul "));
        Assert.Null(UvVideoAnalyzer.LogLine("##hito   "));
        Assert.Null(UvVideoAnalyzer.LogLine("Traceback"));

        // La ruta del equipo del analizador (con el usuario de Windows) no llega al registro que ve el club.
        const string folder = @"C:\Users\Alguien\AppData\Local\Atilen\analizador\Production\analisis\abc";
        Assert.Equal("Listo en 1.7 min.", UvVideoAnalyzer.WithoutLocalPath($@"Listo en 1.7 min: {folder}\resumen.md", folder));
        Assert.Equal("Listo en 1.7 min.", UvVideoAnalyzer.WithoutLocalPath($@"Listo en 1.7 min: {folder.ToUpperInvariant()}\resumen.md", folder));
        Assert.Equal(@"…\resumen.md", UvVideoAnalyzer.WithoutLocalPath($@"{folder}\resumen.md", folder));
        Assert.Equal("Equipos separados.", UvVideoAnalyzer.WithoutLocalPath("Equipos separados.", folder));
    }

    [Fact]
    public async Task The_analyzer_receives_pause_and_resume_orders_and_its_state_and_log_are_read()
    {
        if (!OperatingSystem.IsWindows()) return;
        var folder = Directory.CreateTempSubdirectory("tt-analisis-").FullName;
        try
        {
            // Un «analizador» que cuenta su estado, espera una orden por la entrada y la repite como hito.
            var script = Path.Combine(folder, "ordenes.cmd");
            await File.WriteAllTextAsync(script, string.Join("\r\n",
                "@echo off",
                "echo ##estado {\"etapa\":\"pasada\",\"pausado\":false,\"jugadores_seguidos\":12}",
                "set /p orden=",
                "echo ##hito orden %orden%",
                "echo ##progreso 60"));
            var updates = new List<VideoAnalysisUpdate>();
            var control = new VideoAnalysisControl();

            var result = await UvVideoAnalyzer.RunAsync("cmd.exe", ["/c", script], folder, Path.Combine(folder, UvVideoAnalyzer.StderrFile),
                TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(1), (u, _) =>
                {
                    updates.Add(u);
                    if (u.Live is not null) control.Set(true);
                    return Task.CompletedTask;
                }, default, control: control);

            Assert.Equal(0, result.ExitCode);
            Assert.Equal(12, updates.Single(u => u.Live is not null).Live!.PlayersTracked);
            Assert.Equal("orden ##pausa", updates.Single(u => u.Log is not null).Log);
            Assert.Equal(60, updates.Single(u => u.Percent is not null).Percent);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void The_analysis_says_which_analyzer_and_which_models_analyzed_the_video()
    {
        var analysis = VideoAnalysisSamples.Analysis.Replace(
            "\"version\": \"0.1.0\",",
            """
            "version": "1.0.0",
            "analizador": { "nombre": "Ojeador", "version": "1.0.0", "modelos": [
              { "que": "jugadores", "modelo": "RF-DETR Medium", "entrenamiento": "rfdetr-jugadores-20261117", "motor": "TensorRT", "huella": "d5c932ba" },
              { "que": "balon", "modelo": "RF-DETR Medium", "entrenamiento": "rfdetr-balon-20261117-v2", "motor": "TensorRT", "huella": "b46dbd49" },
              { "que": "dorsales", "modelo": "PARSeq", "entrenamiento": "afinado con nuestros partidos", "motor": "PyTorch", "huella": "1a2b3c4d" },
              { "que": "campo", "modelo": "RF-DETR Keypoint" } ] },
            """);

        WithOutput(VideoAnalysisSamples.Proposal, analysis, folder =>
        {
            var run = UvVideoAnalyzer.ReadRun(folder, "analysis/abc");

            Assert.Equal(("Ojeador", "1.0.0"), (run.AnalyzerName, run.AnalyzerVersion));
            Assert.Equal(
                "Jugadores: RF-DETR Medium (rfdetr-jugadores-20261117, TensorRT, huella d5c932ba) · Balón: RF-DETR Medium (rfdetr-balon-20261117-v2, TensorRT, huella b46dbd49) · "
                + "Dorsales: PARSeq (afinado con nuestros partidos, PyTorch, huella 1a2b3c4d) · Campo: RF-DETR Keypoint",
                VideoAnalysisModel.Describe(run.Models));
            // Cada modelo viaja al servidor por separado, con su huella.
            Assert.Equal(new VideoAnalysisModel("balon", "RF-DETR Medium", "rfdetr-balon-20261117-v2", "TensorRT", "b46dbd49"), run.Models[1]);
            Assert.Equal(new VideoAnalysisModel("campo", "RF-DETR Keypoint"), run.Models[3]);
        });
    }

    private static void WithOutput(string proposal, string analysis, Action<string> check)
    {
        var folder = Directory.CreateTempSubdirectory("tt-analisis-").FullName;
        try
        {
            File.WriteAllText(Path.Combine(folder, "acta-propuesta.json"), proposal);
            File.WriteAllText(Path.Combine(folder, "analisis.json"), analysis);
            check(folder);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
