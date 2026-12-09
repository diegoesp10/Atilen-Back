using static Atilen.Application.Tests.VideoAnalysis.Worker.WorkerWorld;

namespace Atilen.Application.Tests.VideoAnalysis.Worker;

// El servicio del trabajador: se presenta, analiza lo que le dan y se despide al pararlo.
public class AnalysisWorkerServiceTests
{
    [Fact]
    public async Task The_worker_introduces_itself_analyzes_what_it_is_given_and_says_goodbye_when_stopped()
    {
        using var disk = new TempFolder();
        var world = new WorkerWorld(disk);
        world.Analyzer.Run = VideoAnalysisSamples.Run();
        world.Api.Jobs.Enqueue(WorkerWorld.Job());
        var service = world.Service();

        await service.StartAsync(default);
        await WaitFor(() => world.Api.Results.Count == 1);
        await service.StopAsync(default);

        Assert.True(world.Api.FirstFresh);
        Assert.Equal(1, world.Api.Forgotten);
    }
}
