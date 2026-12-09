using System.Runtime.CompilerServices;
using Atilen.Application.Abstractions.Videos;
using Atilen.Application.Videos.Analysis;
using Atilen.Infrastructure.Videos.AnalysisWorker;
using Microsoft.Extensions.Logging.Abstractions;
using static Atilen.Application.Tests.VideoAnalysis.Worker.WorkerWorld;

namespace Atilen.Application.Tests.VideoAnalysis.Worker;

// Lo que el trabajador cuenta al servidor mientras analiza, sin hacerle esperar, y las órdenes que le vuelven.
public class JobReporterTests
{
    [Fact]
    public async Task What_the_analyzer_tells_reaches_the_server_without_making_it_wait_and_nothing_is_lost_on_a_cut()
    {
        var api = new FakeAnalyzerApi();
        api.ReportFailures.Enqueue(new AnalyzerServerException(null, "No se llega al servidor", transient: true));
        await using var reporter = new JobReporter(api, WorkerWorld.Job(), new VideoAnalysisControl(), WorkerWorld.Fast, TimeProvider.System, NullLogger.Instance);
        reporter.Start();

        Assert.True(reporter.OnUpdateAsync(new VideoAnalysisUpdate(Log: "Cargando los detectores"), default).IsCompletedSuccessfully);
        await reporter.OnUpdateAsync(new VideoAnalysisUpdate(Percent: 10, Live: new VideoAnalysisLive("tracking", false)), default);
        await reporter.OnUpdateAsync(new VideoAnalysisUpdate(Percent: 30), default);
        await reporter.OnUpdateAsync(new VideoAnalysisUpdate(Percent: 20), default);

        await WaitFor(() => api.LogLines.Contains("Cargando los detectores") && api.ReportsCopy.Any(r => r.Percent == 30));
        Assert.Single(api.LogLines, l => l == "Cargando los detectores");
        Assert.DoesNotContain(api.ReportsCopy, r => r.Percent == 20);
    }

    [Fact]
    public async Task The_answers_pause_resume_or_stop_the_analysis()
    {
        var api = new FakeAnalyzerApi();
        var answer = new StrongBox<AnalyzerCommand>(AnalyzerCommand.Pause);
        api.Answer = _ => answer.Value;
        var control = new VideoAnalysisControl();
        await using var reporter = new JobReporter(api, WorkerWorld.Job(), control, WorkerWorld.Fast, TimeProvider.System, NullLogger.Instance);
        reporter.Start();

        await WaitFor(() => control.Paused);
        answer.Value = AnalyzerCommand.Continue;
        await WaitFor(() => !control.Paused);
        answer.Value = AnalyzerCommand.Stop;
        await WaitFor(() => reporter.Stopped.IsCancellationRequested);
    }

    [Fact]
    public async Task The_last_lines_go_out_before_the_result_twenty_at_a_time()
    {
        var api = new FakeAnalyzerApi();
        await using var reporter = new JobReporter(api, WorkerWorld.Job(), new VideoAnalysisControl(), WorkerWorld.Fast, TimeProvider.System, NullLogger.Instance);
        for (var i = 1; i <= 45; i++) reporter.Log($"Línea {i}");

        await reporter.FlushAsync(default);

        Assert.Equal([20, 20, 5], api.ReportsCopy.Select(r => r.Log!.Count));
        Assert.Equal("Línea 45", api.LogLines.Last());
    }
}
