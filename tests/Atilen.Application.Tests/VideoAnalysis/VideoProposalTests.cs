using Atilen.Application.Videos.Analysis;

namespace Atilen.Application.Tests.VideoAnalysis;

public class VideoProposalTests
{
    [Fact]
    public void The_analyzer_file_is_read_from_both_sides_with_one_line_per_tracked_player()
    {
        var proposal = VideoProposal.Parse(VideoAnalysisSamples.Proposal);

        Assert.Equal([0, 1], proposal.Teams.Select(t => t.Index));
        var grey = proposal.Team(0)!;
        Assert.Equal("#5a5a57", grey.Color);
        Assert.Equal((38, 4, 2, 3, 11, 6), (grey.PossessionPct, grey.Shots, grey.ShotsOnTarget, grey.Corners, grey.ThrowIns, grey.GoalKicks));
        Assert.Equal((VideoPossessionConfidence.Medium, 48.2m, 38), (grey.PossessionConfidence, grey.PossessionBallPct, grey.UsablePossessionPct));
        Assert.Equal(62, proposal.Team(1)!.PossessionPct);

        Assert.Equal([696, 781, 12], proposal.Players.Select(p => p.Tracklet));
        var striker = proposal.Players[0];
        Assert.Equal((0, false, "recortes/tracklet-696.jpg", 14, 950), (striker.Team, striker.Goalkeeper, striker.CropFile, striker.MinutesVisible, striker.DistanceM));
        // Pases completados e intentados (los fallados se suman a los intentados).
        Assert.Equal(new VideoPlayerActions(3, 2, 1, 0, 4, 5, 18, 23, 31), striker.Actions);
        Assert.True(proposal.Players[2].Goalkeeper);
        Assert.Equal(7, proposal.Players[2].ShirtNumber);
    }

    [Fact]
    public void A_broken_or_partial_file_never_gives_impossible_numbers()
    {
        var proposal = VideoProposal.Parse("""
            { "equipos": [ { "id": 0, "color": "rojo", "teamStats": { "possessionPct": 140, "shotsFor": 2, "shotsOnTargetFor": 5, "cornersFor": -3 } }, { "id": 7 } ],
              "jugadores": [ { "tracklet": 5, "equipo": 0, "propuesta": { "shots": 1, "shotsOnTarget": 4, "passes": null } },
                             { "tracklet": 5, "equipo": 1 }, { "tracklet": 9, "equipo": null }, { "tracklet": 10, "equipo": 3 } ] }
            """);

        var team = Assert.Single(proposal.Teams);
        Assert.Null(team.Color);
        Assert.Equal((100, 2, 2, 0), (team.PossessionPct, team.Shots, team.ShotsOnTarget, team.Corners));
        // Sin confianza (un análisis anterior) no se sabe: la posesión se usa como siempre.
        Assert.Null(team.PossessionConfidence);
        Assert.Equal(100, team.UsablePossessionPct);
        var player = Assert.Single(proposal.Players);
        Assert.Equal((1, 1, 0), (player.Actions.Shots, player.Actions.ShotsOnTarget, player.Actions.PassesAttempted));
        Assert.Empty(VideoProposal.Parse("{}").Players);
    }

    [Fact]
    public void Since_ojeador_2_1_2_each_action_brings_its_second_in_the_video_in_order()
    {
        var proposal = VideoProposal.Parse("""
            { "version": 2,
              "equipos": [ { "id": 0, "teamStats": { "cornersFor": 2 }, "momentos": { "corners": [610.04, 120.5], "fouls": [-4, null, 70.26], "shots": [] } },
                           { "id": 1, "teamStats": {} } ],
              "jugadores": [ { "tracklet": 900003, "equipo": 0, "propuesta": { "passes": 2, "passesFailed": 1, "goals": 1 },
                               "momentos": { "passes": [250.26, 12], "passesFailed": [260], "goals": [101.0], "foulsReceived": [400] } },
                             { "tracklet": 900004, "equipo": 0 } ] }
            """);

        var team = proposal.Team(0)!.Moments!;
        Assert.Equal([120.5m, 610.0m], team.Corners);
        // Lo que no es un segundo del vídeo (negativo o vacío) se descarta; lo que falta, sin momentos.
        Assert.Equal([70.3m], team.Fouls);
        Assert.Empty(team.Shots);
        Assert.Empty(team.Goals);
        // Un equipo o un jugador sin momentos (análisis anteriores) no tiene ninguno: null, no listas vacías.
        Assert.Null(proposal.Team(1)!.Moments);
        var moments = proposal.Players.Single(p => p.Tracklet == 900003).Moments!;
        Assert.Equal([12m, 250.3m], moments.PassesCompleted);
        Assert.Equal([260m], moments.PassesFailed);
        Assert.Equal([101m], moments.Goals);
        Assert.Equal([400m], moments.FoulsReceived);
        Assert.Empty(moments.BallLosses);
        Assert.Null(proposal.Players.Single(p => p.Tracklet == 900004).Moments);
        Assert.Null(VideoProposal.Parse(VideoAnalysisSamples.Proposal).Players[0].Moments);
    }

    [Fact]
    public void Since_ojeador_2_2_0_the_goalkeeper_brings_his_distributions_which_do_not_go_to_the_sheet()
    {
        var proposal = VideoProposal.Parse("""
            { "version": 2,
              "equipos": [ { "id": 0, "teamStats": {} }, { "id": 1, "teamStats": {} } ],
              "jugadores": [ { "tracklet": 900001, "equipo": 0, "portero": true, "propuesta": { "saves": 1, "distributions": 2 },
                               "momentos": { "saves": [700], "distributions": [812.04, 790] } },
                             { "tracklet": 900004, "equipo": 0, "propuesta": { "passes": 1 }, "momentos": { "passes": [10] } } ] }
            """);

        var keeper = proposal.Players.Single(p => p.Tracklet == 900001);
        Assert.Equal((1, 2), (keeper.Actions.Saves, keeper.Actions.Distributions));
        Assert.Equal([790m, 812.0m], keeper.Moments!.Distributions);
        Assert.Equal([700m], keeper.Moments.Saves);
        // Un jugador de campo (o un análisis anterior) no trae saques: ninguno.
        var outfield = proposal.Players.Single(p => p.Tracklet == 900004);
        Assert.Equal(0, outfield.Actions.Distributions);
        Assert.Empty(outfield.Moments!.Distributions);
        // Los saques no tienen casilla en el acta, pero se suman al juntar los tramos de un jugador.
        Assert.False((VideoPlayerActions.None with { Distributions = 3 }).HasSheetData);
        Assert.Equal(5, keeper.Actions.Plus(keeper.Actions with { Distributions = 3 }).Distributions);
    }
}
