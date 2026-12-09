using System.Text;
using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Videos;
using Atilen.Application.Common;
using Atilen.Application.Videos.Analysis;
using Atilen.Domain.Videos;
using Atilen.Infrastructure.Videos;

namespace Atilen.Application.Tests.VideoAnalysis;

// Por qué falla el Ojeador: la causa de cada fallo, el analizador que lo intentó, la salida de error y lo que tardó cada
// etapa, tal como lo guarda el servicio de vídeo y lo ve el administrador.
public class VideoAnalysisFailureTests
{
    [Fact]
    public async Task A_failure_keeps_its_cause_the_analyzer_that_tried_its_error_output_and_the_time_of_each_stage()
    {
        var world = new AnalysisWorld();
        await world.Queue.EnqueueAsync(world.ReadyVideo(), default);
        var job = (await world.Processor.ClaimAsync(world.Caller, default))!;
        var analysis = world.Analyses.Items.Single();

        await ReportStageAsync(world, job, "models", AnalysisWorld.Start.AddSeconds(90));
        await ReportStageAsync(world, job, "tracking", AnalysisWorld.Start.AddSeconds(130));
        world.Clock.SetUtcNow(AnalysisWorld.Start.AddMinutes(47).AddSeconds(10));
        var ack = await world.Processor.FailAsync(world.Caller, job.AnalysisId, new AnalyzerFailure(
            job.JobRunId, "El analizador devolvió 1:\n  RuntimeError: CUDA out of memory", Definitive: true, VideoAnalysisFailureCause.Crashed,
            "Traceback (most recent call last):\n  File \"<analizador>\\tt_analisis\\analizador.py\", line 300\nRuntimeError: CUDA out of memory",
            "Ojeador", "2.4.0"), default);

        Assert.True(ack.Accepted);
        // Lo que lee el cuerpo técnico, en una línea; la causa y el analizador, para contarlos.
        Assert.Equal((VideoAnalysisStatus.Failed, VideoAnalysisFailureCause.Crashed, "Ojeador 2.4.0", "El analizador devolvió 1: RuntimeError: CUDA out of memory"),
            (analysis.Status, analysis.FailureCause, analysis.Analyzer, analysis.Error));

        var detail = await AdminQuery(world).Handle(new GetAdminVideoAnalysisQuery(analysis.VideoId), default);

        Assert.Equal([("download", 90, false), ("models", 40, false), ("tracking", 2700, false)], detail.Stages.Select(s => (s.Stage, s.Seconds, s.Current)));
        Assert.Equal((VideoAnalysisFailureCause.Crashed, "Ojeador 2.4.0", world.Caller.WorkerId), (detail.FailureCause, detail.Analyzer, detail.WorkerId));
        // La salida de error, entera y con sus saltos de línea.
        Assert.Equal(1, detail.Diagnostics!.Attempt);
        Assert.StartsWith("Traceback (most recent call last):\n  File \"<analizador>", detail.Diagnostics.Text);
        Assert.EndsWith("RuntimeError: CUDA out of memory", detail.Diagnostics.Text);
    }

    [Fact]
    public async Task Without_a_cause_it_is_unknown_and_each_failed_attempt_replaces_the_error_output_of_the_one_before()
    {
        var world = new AnalysisWorld();
        var video = world.ReadyVideo();
        await world.Queue.EnqueueAsync(video, default);
        var job = (await world.Processor.ClaimAsync(world.Caller, default))!;
        var analysis = world.Analyses.Items.Single();

        // Un trabajador de antes no dice la causa ni el analizador.
        await world.Processor.FailAsync(world.Caller, job.AnalysisId, new AnalyzerFailure(job.JobRunId, "Se cortó la red", false, Diagnostics: "primer intento"), default);
        Assert.Equal((VideoAnalysisStatus.Pending, VideoAnalysisFailureCause.Unknown, null), (analysis.Status, analysis.FailureCause, analysis.Analyzer));

        world.Clock.SetUtcNow(AnalysisWorld.Start.AddMinutes(1));
        job = (await world.Processor.ClaimAsync(world.Caller, default))!;
        Assert.Null(analysis.FailureCause);
        await world.Processor.FailAsync(world.Caller, job.AnalysisId,
            new AnalyzerFailure(job.JobRunId, "Colgado", true, VideoAnalysisFailureCause.Hung, "segundo intento", "Ojeador", "2.4.0"), default);

        var detail = await AdminQuery(world).Handle(new GetAdminVideoAnalysisQuery(video.Id), default);
        Assert.Equal((2, "segundo intento", VideoAnalysisFailureCause.Hung), (detail.Diagnostics!.Attempt, detail.Diagnostics.Text, detail.FailureCause));

        // Volver a analizar: la salida de error de la petición anterior ya no explica nada.
        world.Clock.SetUtcNow(AnalysisWorld.Start.AddMinutes(2));
        analysis.Restart(video, world.Clock.GetUtcNow());
        detail = await AdminQuery(world).Handle(new GetAdminVideoAnalysisQuery(video.Id), default);
        Assert.Equal((null, null, null), (detail.Diagnostics, detail.FailureCause, detail.Analyzer));
        Assert.Empty(detail.Stages);
    }

    [Fact]
    public async Task While_it_runs_the_admin_sees_the_stage_in_progress_with_what_it_has_taken_so_far()
    {
        var world = new AnalysisWorld();
        var video = world.ReadyVideo();
        await world.Queue.EnqueueAsync(video, default);
        var job = (await world.Processor.ClaimAsync(world.Caller, default))!;
        await ReportStageAsync(world, job, "models", AnalysisWorld.Start.AddSeconds(30));
        world.Clock.SetUtcNow(AnalysisWorld.Start.AddMinutes(5));

        var detail = await AdminQuery(world).Handle(new GetAdminVideoAnalysisQuery(video.Id), default);

        Assert.Equal([("download", 30, false), ("models", 270, true)], detail.Stages.Select(s => (s.Stage, s.Seconds, s.Current)));
        Assert.Null(detail.Diagnostics);
    }

    [Fact]
    public async Task Only_the_admin_sees_an_analysis_inside_and_a_video_without_analysis_is_not_found()
    {
        var world = new AnalysisWorld();
        var video = world.ReadyVideo();
        await world.Queue.EnqueueAsync(video, default);

        await Assert.ThrowsAsync<ForbiddenException>(() =>
            new GetAdminVideoAnalysisHandler(new User(IsAdmin: false), world.Analyses, world.Clock).Handle(new GetAdminVideoAnalysisQuery(video.Id), default));
        await Assert.ThrowsAsync<NotFoundException>(() => AdminQuery(world).Handle(new GetAdminVideoAnalysisQuery(Guid.NewGuid()), default));
    }

    [Fact]
    public void The_installed_analyzer_is_read_from_its_package()
    {
        Assert.Equal(new VideoAnalyzerIdentity("Ojeador", "2.4.0"),
            UvVideoAnalyzer.IdentityFrom("\"\"\"El analizador.\"\"\"\n\nNOMBRE = \"Ojeador\"\n__version__ = \"2.4.0\"\n"));
        Assert.Equal(new VideoAnalyzerIdentity("Ojeador", "2.5.0"), UvVideoAnalyzer.IdentityFrom("__version__ = '2.5.0'\r\n"));
        Assert.Null(UvVideoAnalyzer.IdentityFrom("NOMBRE = \"Ojeador\"\n"));
    }

    // El trabajador lee la versión del paquete del analizador: si cambia cómo se escribe, esto falla antes que los fallos
    // se queden sin versión.
    [Fact]
    public void The_real_package_of_the_analyzer_says_its_name_and_version()
    {
        var source = File.ReadAllText(Path.Combine(BackendFolder(), "src", "Atilen.Analisis", "tt_analisis", "__init__.py"), Encoding.UTF8);

        var identity = UvVideoAnalyzer.IdentityFrom(source);

        Assert.NotNull(identity);
        Assert.Equal("Ojeador", identity.Name);
        Assert.Matches(@"^\d+\.\d+\.\d+", identity.Version);
    }

    [Fact]
    public void The_error_output_goes_without_the_paths_of_the_worker_computer()
    {
        const string profile = @"C:\Users\Usuario";
        const string output = @"C:\Users\Usuario\AppData\Local\Atilen\trabajador\analysis\abc";
        const string analyzer = @"D:\Atilen\backend\src\Atilen.Analisis\";
        var text = $"""
            File "{output}\plantillas.json"
            File "{analyzer.ToUpperInvariant()}tt_analisis\analizador.py", line 3
            {profile.ToLowerInvariant()}\AppData\Local\uv\cache
            """;

        Assert.Equal("""
            File "<salida>\plantillas.json"
            File "<analizador>\tt_analisis\analizador.py", line 3
            ~\AppData\Local\uv\cache
            """, UvVideoAnalyzer.WithoutLocalPaths(text, analyzer, output, profile));
        // Una ruta tan corta como una unidad lo cambiaría todo: se deja.
        Assert.Equal(@"C:\algo", UvVideoAnalyzer.WithoutLocalPaths(@"C:\algo", @"C:\", @"C:\", @"C:\"));
    }

    [Fact]
    public void A_huge_error_output_is_read_by_its_ends_and_fits_in_what_is_kept()
    {
        var folder = Directory.CreateTempSubdirectory("tt-analisis-").FullName;
        try
        {
            var stderr = Path.Combine(folder, UvVideoAnalyzer.StderrFile);
            var noise = string.Concat(Enumerable.Repeat("UserWarning: aviso repetido en cada fotograma\n", 70_000));
            File.WriteAllText(stderr, $"Cargando los modelos en {folder}\n{noise}Traceback (most recent call last):\nRuntimeError: fin", new UTF8Encoding(false));

            var text = UvVideoAnalyzer.Diagnostics(stderr, @"D:\no-existe", folder)!;

            Assert.StartsWith("Cargando los modelos en <salida>", text);
            Assert.EndsWith("RuntimeError: fin", text);
            Assert.Contains("bytes sin leer", text);
            Assert.True(text.Length <= VideoAnalysisDiagnostics.MaxTextLength);

            File.WriteAllText(stderr, "");
            Assert.Null(UvVideoAnalyzer.Diagnostics(stderr, @"D:\no-existe", folder));
            Assert.Null(UvVideoAnalyzer.Diagnostics(Path.Combine(folder, "no-esta.txt"), @"D:\no-existe", folder));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    private static async Task ReportStageAsync(AnalysisWorld world, AnalyzerJob job, string stage, DateTimeOffset at)
    {
        world.Clock.SetUtcNow(at);
        await world.Processor.ReportAsync(world.Caller, job.AnalysisId, new AnalyzerReport(Live: new VideoAnalysisLive(stage, false)), default);
    }

    private static GetAdminVideoAnalysisHandler AdminQuery(AnalysisWorld world) => new(new User(IsAdmin: true), world.Analyses, world.Clock);

    private static string BackendFolder()
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
            if (File.Exists(Path.Combine(folder.FullName, "Atilen.slnx"))) return folder.FullName;
        throw new DirectoryNotFoundException("No se encuentra la carpeta del backend subiendo desde la de los tests.");
    }

    private sealed record User(bool IsAdmin) : ICurrentUser
    {
        public Guid? UserId => Guid.NewGuid();
        public bool IsAuthenticated => true;
        public AccountType? AccountType => null;
        public Guid? PlayerId => null;
        public Guid? CoachId => null;
        public Guid? ClubId => null;
    }
}
