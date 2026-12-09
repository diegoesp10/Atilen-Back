using Atilen.Application.Videos.Analysis;
using Atilen.Domain.OfficialSheets;
using static Atilen.Application.Tests.VideoAnalysis.AnalysisProposalFixture;

namespace Atilen.Application.Tests.VideoAnalysis;

// Lo que ve el cuerpo técnico de la propuesta del vídeo: el estado de cada vídeo, los jugadores y equipos
// propuestos y el segundo de cada acción.
public class ProposalViewTests
{
    [Fact]
    public async Task The_staff_sees_the_state_of_each_video_and_the_proposal_when_it_is_ready()
    {
        var f = new AnalysisProposalFixture();
        var waiting = await f.Get(f.StaffUser).Handle(new(f.Squad.Id, f.Played.Id), default);
        Assert.True(waiting is { Enabled: true, CanManage: true });
        Assert.Equal(VideoAnalysisState.NotRequested, Assert.Single(waiting.Videos).State);

        f.Analyzed();
        var ready = Assert.Single((await f.Get(f.StaffUser).Handle(new(f.Squad.Id, f.Played.Id), default)).Videos);

        Assert.Equal(VideoAnalysisState.Ready, ready.State);
        Assert.Equal((19.3m, 67.1m, true, false), (ready.Quality!.BallFramesPct, ready.Quality.CalibratedFramesPct, ready.Quality.LowBall, ready.Quality.LowCalibration));
        Assert.Equal([(0, 38, 2), (1, 62, 1)], ready.Teams.Select(t => (t.Index, t.PossessionPct ?? -1, t.Players)));
        Assert.Equal([696, 781, 12], ready.Players.Select(p => p.Tracklet));
        // Solo tienen recorte los jugadores cuyo recorte guardó el analizador.
        Assert.Equal($"/api/squads/{f.Squad.Id}/matches/{f.Played.Id}/video-analysis/crops/696?videoId={f.Video.Id}&v={f.Analysis.FinishedAt!.Value.ToUnixTimeSeconds()}", ready.Players[0].CropUrl);
        Assert.Null(ready.Players[2].CropUrl);
        Assert.All(ready.Players, p => Assert.Null(p.SquadPlayerId));
    }

    [Fact]
    public async Task With_the_official_sheet_each_player_comes_by_shirt_number_with_our_team_and_squad_player_proposed()
    {
        var f = new AnalysisProposalFixture();
        f.Sheet = OfficialMatchSheet.Create(f.Played.Id, "test", "1", null, Now);
        f.Sheet.Apply(new OfficialSheetData(null, "CD Vallobín", "Real Titánico", 2, 1,
        [
            Line(MatchSide.Home, 9, "FERNANDEZ, PELAYO"),
            Line(MatchSide.Home, 1, "SUAREZ, NEL"),
            Line(MatchSide.Away, 9, "GARCIA, JUAN"),
        ], []), Now);
        // El analizador dejó a cada jugador por su dorsal: el equipo 1 lleva los dorsales del local (el Vallobín).
        f.Analyzed("""
            {"version": 2, "identificados": true,
             "equipos": [{"id": 0, "lado": "visitante", "color": "#c03030"}, {"id": 1, "lado": "local", "color": "#20304a"}],
             "jugadores": [
               {"tracklet": 901009, "equipo": 1, "dorsal": 9, "nombreActa": "FERNANDEZ, PELAYO", "confianzaDorsal": 0.71, "tramos": 12, "minutosALaVista": 30},
               {"tracklet": 901001, "equipo": 1, "portero": true, "dorsal": 1, "nombreActa": "SUAREZ, NEL", "confianzaDorsal": 0.6, "tramos": 3, "minutosALaVista": 40},
               {"tracklet": 900009, "equipo": 0, "dorsal": 9, "nombreActa": "GARCIA, JUAN", "confianzaDorsal": 0.5, "tramos": 8, "minutosALaVista": 25}],
             "calidad": {"sinIdentificarS": {"0": 300.4, "1": 120}}}
            """);

        var ready = Assert.Single((await f.Get(f.StaffUser).Handle(new(f.Squad.Id, f.Played.Id), default)).Videos);

        Assert.True(ready.Identified);
        Assert.Equal(1, ready.SuggestedOurTeam);
        Assert.Equal([MatchSide.Away, MatchSide.Home], ready.Teams.Select(t => t.Side!.Value));
        Assert.Equal(new Dictionary<int, int> { [0] = 300, [1] = 120 }, ready.UnidentifiedSeconds);
        // Por equipo y dorsal; los nuestros con la ficha que el acta cruza con ese dorsal, el rival sin ninguna.
        Assert.Equal([(0, 9), (1, 1), (1, 9)], ready.Players.Select(p => (p.Team, p.ShirtNumber!.Value)));
        var pelayo = ready.Players.Single(p => p.Tracklet == 901009);
        Assert.Equal((f.Pelayo.Id, "FERNANDEZ, PELAYO", 0.71m), (pelayo.SuggestedSquadPlayerId!.Value, pelayo.SheetName, pelayo.ShirtConfidence!.Value));
        Assert.NotNull(ready.Players.Single(p => p.Tracklet == 901001).SuggestedSquadPlayerId);
        Assert.Null(ready.Players.Single(p => p.Tracklet == 900009).SuggestedSquadPlayerId);
    }

    [Fact]
    public async Task Since_2_3_the_ball_is_measured_over_the_time_in_play_and_that_decides_the_low_quality_warning()
    {
        var f = new AnalysisProposalFixture();
        // El balón, en el 19,3 % de los fotogramas pero en el 48,2 % del tiempo en juego: el resto estaba parado.
        f.Analyzed("""
            {"version": 2, "equipos": [{"id": 0}, {"id": 1}], "jugadores": [],
             "calidad": {"balonEnJuego": {"enJuegoPct": 40.04, "vistoPct": 48.23, "trayectoriaPct": 47}}}
            """);

        var quality = Assert.Single((await f.Get(f.StaffUser).Handle(new(f.Squad.Id, f.Played.Id), default)).Videos).Quality!;

        // Lo que tiene trayectoria incluye lo visto: un archivo que diga menos se sube a lo visto.
        Assert.Equal((19.3m, 40.0m, 48.2m, 48.2m), (quality.BallFramesPct, quality.InPlayPct!.Value, quality.BallSeenInPlayPct!.Value, quality.BallTrackedInPlayPct!.Value));
        Assert.False(quality.LowBall);
    }

    [Fact]
    public async Task Each_action_of_the_proposal_comes_with_its_second_in_the_video_to_watch_it()
    {
        var f = new AnalysisProposalFixture();
        f.Analyzed("""
            {"version": 2,
             "equipos": [{"id": 0, "teamStats": {"cornersFor": 2, "throwInsFor": 1}, "momentos": {"corners": [610.0, 120.5], "throwIns": [33.2]}},
                         {"id": 1, "teamStats": {"foulsCommitted": 1}, "momentos": {"fouls": [400.0]}}],
             "jugadores": [
               {"tracklet": 696, "equipo": 0, "minutosALaVista": 30, "propuesta": {"passes": 2, "passesFailed": 1, "recoveries": 1},
                "momentos": {"passes": [12.0, 250.3], "passesFailed": [260.0], "recoveries": [240.0]}},
               {"tracklet": 781, "equipo": 0, "minutosALaVista": 20, "propuesta": {"passes": 3}}]}
            """);

        var ready = Assert.Single((await f.Get(f.StaffUser).Handle(new(f.Squad.Id, f.Played.Id), default)).Videos);

        // Con el tipo del archivo, para reproducirlo en cada momento.
        Assert.Equal(f.Video.ContentType, ready.ContentType);
        var ours = ready.Teams.Single(t => t.Index == 0).Moments!;
        Assert.Equal([120.5m, 610.0m], ours.Corners);
        Assert.Equal([33.2m], ours.ThrowIns);
        Assert.Equal([400.0m], ready.Teams.Single(t => t.Index == 1).Moments!.Fouls);
        var moments = ready.Players.Single(p => p.Tracklet == 696).Moments!;
        Assert.Equal([12.0m, 250.3m], moments.PassesCompleted);
        Assert.Equal([260.0m], moments.PassesFailed);
        Assert.Equal([240.0m], moments.Recoveries);
        // Un jugador sin momentos (un análisis anterior a Ojeador 2.1.2) no tiene nada que ver: null, no listas vacías.
        Assert.Null(ready.Players.Single(p => p.Tracklet == 781).Moments);
    }

    [Fact]
    public async Task Without_the_official_sheet_nothing_is_proposed()
    {
        var f = new AnalysisProposalFixture();
        f.Analyzed();
        var ready = Assert.Single((await f.Get(f.StaffUser).Handle(new(f.Squad.Id, f.Played.Id), default)).Videos);
        Assert.False(ready.Identified);
        Assert.Null(ready.SuggestedOurTeam);
        Assert.All(ready.Players, p => Assert.Null(p.SuggestedSquadPlayerId));
    }
}
