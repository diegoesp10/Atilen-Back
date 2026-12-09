using System.Runtime.CompilerServices;
using Atilen.Application.Abstractions.Videos;
using Atilen.Application.Videos.Analysis;
using Atilen.Domain.Videos;
using static Atilen.Application.Tests.VideoAnalysis.Worker.WorkerWorld;

namespace Atilen.Application.Tests.VideoAnalysis.Worker;

// Un análisis en el trabajador: descargar el vídeo, analizarlo y devolver el resultado, con la parada, la pausa,
// los fallos y el apagado a mitad.
public class AnalysisRunTests
{
    [Fact]
    public async Task The_video_is_downloaded_to_the_worker_and_the_result_goes_back_with_its_models()
    {
        using var disk = new TempFolder();
        var world = new WorkerWorld(disk);
        world.Analyzer.Run = VideoAnalysisSamples.Run() with { Models = [new VideoAnalysisModel("balon", "RF-DETR Medium", "rfdetr-balon-20261117-v2", "PyTorch", "7ac16f16")] };
        world.Analyzer.Updates = [new(Log: "Equipos separados"), new(Percent: 50, Live: new VideoAnalysisLive("tracking", false))];
        var job = WorkerWorld.Job();

        await world.Runner.RunAsync(job, default);

        Assert.Equal(Path.Combine(world.Copies.DownloadFolder(job.VideoId), "comprimido.mp4"), world.Analyzer.Request!.VideoPath);
        Assert.Equal(world.Copies.OutputFolder(job.VideoId), world.Analyzer.Request.OutputFolder);
        Assert.Equal(("CD Vallobín", "Real Titánico", (decimal?)100m), (world.Analyzer.Request.OurTeam, world.Analyzer.Request.RivalTeam, world.Analyzer.Request.PitchLengthM));
        Assert.Equal(1, world.Api.Downloads);
        var result = Assert.Single(world.Api.Results);
        Assert.Equal(($"analisis/{job.VideoId:N}", job.JobRunId, "Ojeador", "7ac16f16"), (result.OutputPath, result.JobRunId, result.AnalyzerName, result.Models.Single().Fingerprint));
        Assert.Equal([696, 781], result.Crops.Select(c => c.Tracklet));
        Assert.Contains("Equipos separados", world.Api.LogLines);
        Assert.Empty(world.Api.Failures);
    }

    [Fact]
    public async Task When_the_server_says_stop_the_analyzer_is_cut_nothing_is_delivered_and_its_run_is_closed()
    {
        using var disk = new TempFolder();
        var world = new WorkerWorld(disk);
        world.Analyzer.Run = VideoAnalysisSamples.Run();
        var cut = false;
        world.Analyzer.WhileRunning = async (_, token) =>
        {
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(30), token);
            }
            catch (OperationCanceledException)
            {
                cut = true;
                throw;
            }
        };
        // Mientras se baja el vídeo sigue; con el analizador ya en marcha, el servidor dice que pare.
        world.Api.Answer = _ => world.Analyzer.Request is null ? AnalyzerCommand.Continue : AnalyzerCommand.Stop;
        var job = WorkerWorld.Job();

        await world.Runner.RunAsync(job, default);

        Assert.True(cut);
        Assert.Empty(world.Api.Results);
        Assert.Empty(world.Api.Failures);
        // Solo el aviso de que ha parado, para que el servidor cierre su ejecución en «Trabajos».
        Assert.Equal(job.JobRunId, Assert.Single(world.Api.Releases).JobRunId);
    }

    [Fact]
    public async Task A_pause_from_the_app_reaches_the_analyzer_and_so_does_the_resume()
    {
        using var disk = new TempFolder();
        var world = new WorkerWorld(disk);
        world.Analyzer.Run = VideoAnalysisSamples.Run();
        var answer = new StrongBox<AnalyzerCommand>(AnalyzerCommand.Pause);
        world.Api.Answer = _ => answer.Value;
        var timeline = new List<bool>();
        world.Analyzer.WhileRunning = async (control, token) =>
        {
            // Pausado ya al pedirlo (y mientras se bajaba el vídeo): empieza parado hasta que lo reanudan.
            timeline.Add(control.Paused);
            answer.Value = AnalyzerCommand.Continue;
            await WaitFor(() => !control.Paused, token);
            answer.Value = AnalyzerCommand.Pause;
            await WaitFor(() => control.Paused, token);
            timeline.Add(control.Paused);
            answer.Value = AnalyzerCommand.Continue;
            await WaitFor(() => !control.Paused, token);
            timeline.Add(control.Paused);
        };

        await world.Runner.RunAsync(WorkerWorld.Job(paused: true), default);

        Assert.Equal([true, true, false], timeline);
        Assert.Single(world.Api.Results);
    }

    [Fact]
    public async Task A_failure_of_the_analysis_itself_is_definitive_and_a_passing_one_is_not()
    {
        using var disk = new TempFolder();
        var world = new WorkerWorld(disk);
        var job = WorkerWorld.Job();
        world.Analyzer.Failure = new VideoAnalysisException(VideoAnalysisFailureCause.NoGpu,
            "Este equipo no tiene una GPU que el analizador pueda usar (torch no ve CUDA): el vídeo no se analiza.", "RuntimeError: no CUDA GPUs are available");

        await world.Runner.RunAsync(job, default);
        world.Analyzer.Failure = new IOException("El disco se llenó");
        await world.Runner.RunAsync(job, default);

        Assert.Equal([(job.JobRunId, true), (job.JobRunId, false)], world.Api.Failures.Select(f => (f.JobRunId, f.Definitive)));
        Assert.StartsWith("Este equipo no tiene una GPU", world.Api.Failures[0].Message);
        Assert.Equal("El disco se llenó", world.Api.Failures[1].Message);
        Assert.Empty(world.Api.Results);

        // Con su causa, la salida de error del analizador si la hay y qué analizador está instalado.
        Assert.Equal([(VideoAnalysisFailureCause.NoGpu, "RuntimeError: no CUDA GPUs are available"), (VideoAnalysisFailureCause.Transient, null)],
            world.Api.Failures.Select(f => (f.Cause, f.Diagnostics)));
        Assert.All(world.Api.Failures, f => Assert.Equal(("Ojeador", "2.4.0"), (f.AnalyzerName, f.AnalyzerVersion)));
    }

    [Fact]
    public async Task Shutting_down_mid_analysis_gives_the_video_back_to_the_queue()
    {
        using var disk = new TempFolder();
        var world = new WorkerWorld(disk);
        var job = WorkerWorld.Job();
        using var stopping = new CancellationTokenSource();
        world.Analyzer.WhileRunning = async (_, token) =>
        {
            await stopping.CancelAsync();
            await Task.Delay(TimeSpan.FromSeconds(30), token);
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => world.Runner.RunAsync(job, stopping.Token));

        Assert.Equal(job.JobRunId, Assert.Single(world.Api.Releases).JobRunId);
        Assert.Empty(world.Api.Results);
        Assert.Empty(world.Api.Failures);
    }
}
