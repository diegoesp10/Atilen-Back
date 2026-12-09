using Atilen.Application.Common;
using Atilen.Application.Videos.Analysis;
using Atilen.Domain.Videos;
using static Atilen.Application.Tests.VideoAnalysis.AnalysisProposalFixture;

namespace Atilen.Application.Tests.VideoAnalysis;

// La huella ligera del análisis, con la que la página sabe si algo cambió.
public class AnalysisStampTests
{
    [Fact]
    public async Task La_huella_ligera_es_la_del_analisis_entero_y_cambia_al_avanzar()
    {
        var f = new AnalysisProposalFixture();
        var analysis = MatchVideoAnalysis.Queue(f.Video, Now);
        f.Analyses.Items.Add(analysis);

        var queued = await f.Get(f.StaffUser).Handle(new GetVideoAnalysisQuery(f.Squad.Id, f.Played.Id), default);
        Assert.Equal(queued.Stamp, (await f.Stamp(f.StaffUser).Handle(new GetVideoAnalysisStampQuery(f.Squad.Id, f.Played.Id), default)).Stamp);

        analysis.Start(Now);
        analysis.ReportLive(12, "Jugadores", null, Now.AddSeconds(5));
        var running = await f.Get(f.StaffUser).Handle(new GetVideoAnalysisQuery(f.Squad.Id, f.Played.Id), default);
        Assert.NotEqual(queued.Stamp, running.Stamp);
        Assert.Equal(running.Stamp, (await f.Stamp(f.StaffUser).Handle(new GetVideoAnalysisStampQuery(f.Squad.Id, f.Played.Id), default)).Stamp);

        analysis.AddLog("Campo calibrado", Now.AddSeconds(6));
        Assert.NotEqual(running.Stamp, (await f.Stamp(f.StaffUser).Handle(new GetVideoAnalysisStampQuery(f.Squad.Id, f.Played.Id), default)).Stamp);
    }

    [Fact]
    public async Task La_huella_tiene_los_permisos_del_analisis()
    {
        var f = new AnalysisProposalFixture();
        var stranger = new User(ClubId: Guid.NewGuid(), UserId: Guid.NewGuid());

        await Assert.ThrowsAsync<ForbiddenException>(() => f.Stamp(stranger).Handle(new GetVideoAnalysisStampQuery(f.Squad.Id, f.Played.Id), default));
    }
}
