using Atilen.Application.Common;
using Atilen.Application.Videos.Analysis;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.OfficialSheets;
using Atilen.Domain.Performances;
using Atilen.Domain.Squads;
using Atilen.Domain.Videos;
using static Atilen.Application.Tests.VideoAnalysis.AnalysisProposalFixture;

namespace Atilen.Application.Tests.VideoAnalysis;

// Volcar la propuesta al acta interna: lo que se marca, lo que ya había y los jugadores que se pueden asignar.
public class ProposalApplyTests
{
    [Fact]
    public async Task What_the_staff_accepts_goes_to_the_sheet_in_its_name_and_the_assignment_is_remembered()
    {
        var f = new AnalysisProposalFixture();
        f.Analyzed();

        var result = await f.Apply(f.StaffUser).Handle(f.Everything(), default);

        // Datos de equipo, vistos desde el equipo que el técnico dijo que era el suyo (el 0).
        var team = f.TeamStats.Single();
        Assert.Equal((38, 4, 9, 2, 5, 3, 1, 11, 14, 6, 4),
            (team.PossessionPct, team.ShotsFor, team.ShotsAgainst, team.ShotsOnTargetFor, team.ShotsOnTargetAgainst, team.CornersFor, team.CornersAgainst,
                team.ThrowInsFor, team.ThrowInsAgainst, team.GoalKicksFor, team.GoalKicksAgainst));
        Assert.Equal((f.Coach.Id, (Guid?)null), (team.RecordedByCoachId, team.RecordedByClubId));
        // Con qué analizador salieron del vídeo, también en el acta que se devuelve.
        Assert.Equal(("Ojeador 0.1.0", team.UpdatedAt), (team.VideoAnalyzer, team.FromVideoAt));
        Assert.Equal("Ojeador 0.1.0", result.Sheet.TeamStats!.VideoAnalyzer);

        // Los dos tramos de Pelayo se suman en su línea, que se crea con los minutos que se le ha visto.
        var line = Assert.Single(f.Performances);
        Assert.Equal((f.Pelayo.Id, 20, false, 4, 2, 1, 6, 6, 25, 31),
            (line.SquadPlayerId, line.MinutesPlayed, line.Started, line.Shots, line.ShotsOnTarget, line.Goals, line.Recoveries, line.BallLosses, line.PassesCompleted, line.PassesAttempted));
        Assert.Equal((f.Coach.Id, (Guid?)null), (line.RecordedByCoachId, line.RecordedByClubId));
        Assert.NotNull(line.Rating);

        Assert.Equal((11, 1, 0), (result.TeamValuesWritten, result.LinesWritten, result.PlayersWithoutChanges));
        Assert.Equal(1, f.Saves);
        Assert.NotNull(result.Sheet.TeamStats);
        Assert.NotNull(result.Sheet.Entries.Single(e => e.Player.Id == f.Pelayo.Id).Performance);

        var part = Assert.Single(result.Analysis.Videos);
        Assert.Equal(0, part.OurTeam);
        Assert.NotNull(part.AppliedAt);
        Assert.Equal([f.Pelayo.Id, f.Pelayo.Id], part.Players.Where(p => p.Team == 0).Select(p => p.SquadPlayerId!.Value));
    }

    [Fact]
    public async Task Data_already_in_the_sheet_is_only_replaced_after_an_explicit_confirmation()
    {
        var f = new AnalysisProposalFixture();
        f.Analyzed();
        f.Performances.Add(PlayerMatchPerformance.Record(f.Squad, f.Pelayo, f.Played, SquadEditor.Coach(f.Coach.Id),
            new PerformanceStats(true, 90, 2, 1, 6, 3, 0, 2, 0, 0, 1, false, "Muy activo"), Now));
        f.TeamStats.Add(TeamMatchStats.Record(f.Squad, f.Played, SquadEditor.Coach(f.Coach.Id),
            new TeamMatchStatsData(55, 3, 1, 4, 9, 2, 5, 0, 0, 12, 9, 0, 0, "Presión alta"), Now));

        var error = await Assert.ThrowsAsync<ConflictException>(() => f.Apply(f.StaffUser).Handle(f.Everything(), default));

        Assert.Equal(ErrorCode.VideoAnalysisOverwrite, error.Code);
        Assert.Equal("posesión (55 → 38), tiros de Pelayo Fernández (6 → 4), tiros a puerta de Pelayo Fernández (3 → 2)", error.Args.Single());
        Assert.Equal(0, f.Saves);
        Assert.Equal((55, 6, 2), (f.TeamStats.Single().PossessionPct, f.Performances.Single().Shots, f.Performances.Single().Goals));
        Assert.Null(f.Analysis.AppliedAt);

        await f.Apply(f.StaffUser).Handle(f.Everything() with { Overwrite = true }, default);

        var line = f.Performances.Single();
        // Lo que el vídeo no sabe (minutos, titular, asistencias, tarjetas, notas) se queda como estaba, y sus goles también.
        Assert.Equal((90, true, 2, 1, 1, "Muy activo"), (line.MinutesPlayed, line.Started, line.Goals, line.Assists, line.YellowCards, line.Notes));
        Assert.Equal((4, 2, 6, 25, 31), (line.Shots, line.ShotsOnTarget, line.Recoveries, line.PassesCompleted, line.PassesAttempted));
        Assert.Equal((38, 12, "Presión alta"), (f.TeamStats.Single().PossessionPct, f.TeamStats.Single().FoulsCommitted, f.TeamStats.Single().Notes));
        Assert.Equal(1, f.Saves);
    }

    [Fact]
    public async Task Only_what_is_ticked_is_written()
    {
        var f = new AnalysisProposalFixture();
        f.Analyzed();

        var result = await f.Apply(f.StaffUser).Handle(
            new(f.Squad.Id, f.Played.Id, [new ApplyVideoPart(f.Video.Id, 1, [])], [VideoTeamField.Possession, VideoTeamField.Corners], false), default);

        var team = f.TeamStats.Single();
        Assert.Equal((62, 1, 3, 0, 0, 0), (team.PossessionPct, team.CornersFor, team.CornersAgainst, team.ShotsFor, team.ThrowInsFor, team.GoalKicksFor));
        Assert.Empty(f.Performances);
        Assert.Equal((3, 0), (result.TeamValuesWritten, result.LinesWritten));
        Assert.Equal(1, f.Analysis.OurTeam);
    }

    [Fact]
    public async Task A_tracked_player_must_exist_be_of_the_chosen_team_and_go_once()
    {
        var f = new AnalysisProposalFixture();
        f.Analyzed();
        ApplyVideoAnalysisCommand With(params VideoTrackletAssignment[] players) =>
            new(f.Squad.Id, f.Played.Id, [new ApplyVideoPart(f.Video.Id, 0, players)], [], false);

        Assert.Equal(ErrorCode.VideoAnalysisTrackletUnknown,
            (await Assert.ThrowsAsync<DomainException>(() => f.Apply(f.StaffUser).Handle(With(new VideoTrackletAssignment(5, f.Pelayo.Id)), default))).Code);
        Assert.Equal(ErrorCode.VideoAnalysisTrackletOtherTeam,
            (await Assert.ThrowsAsync<DomainException>(() => f.Apply(f.StaffUser).Handle(With(new VideoTrackletAssignment(12, f.Pelayo.Id)), default))).Code);
        Assert.Equal(ErrorCode.VideoAnalysisTrackletRepeated,
            (await Assert.ThrowsAsync<DomainException>(() => f.Apply(f.StaffUser).Handle(With(new(696, f.Pelayo.Id), new(696, f.Pelayo.Id)), default))).Code);
        Assert.Equal(ErrorCode.VideoAnalysisNothingSelected,
            (await Assert.ThrowsAsync<DomainException>(() => f.Apply(f.StaffUser).Handle(With(), default))).Code);
        Assert.Equal(0, f.Saves);
        Assert.Empty(f.Performances);
    }

    [Fact]
    public async Task With_the_official_sheet_our_team_is_the_one_on_our_side_and_rival_players_never_go_to_our_squad()
    {
        var f = new AnalysisProposalFixture();
        f.Sheet = OfficialMatchSheet.Create(f.Played.Id, "test", "1", null, Now);
        f.Sheet.Apply(new OfficialSheetData(null, "CD Vallobín", "Real Titánico", 2, 1,
            [Line(MatchSide.Home, 9, "FERNANDEZ, PELAYO"), Line(MatchSide.Away, 9, "GARCIA, JUAN")], []), Now);
        // Por los dorsales, el equipo 1 es el local (el Vallobín) y el 0 el rival.
        f.Analyzed("""
            {"version": 2, "identificados": true,
             "equipos": [{"id": 0, "lado": "visitante", "teamStats": {"possessionPct": 35, "possessionConfidence": "alta", "shotsFor": 2}},
                         {"id": 1, "lado": "local", "teamStats": {"possessionPct": 65, "possessionConfidence": "alta", "shotsFor": 7}}],
             "jugadores": [
               {"tracklet": 901009, "equipo": 1, "dorsal": 9, "nombreActa": "FERNANDEZ, PELAYO", "minutosALaVista": 30},
               {"tracklet": 900009, "equipo": 0, "dorsal": 9, "nombreActa": "GARCIA, JUAN", "minutosALaVista": 25}]}
            """);
        ApplyVideoAnalysisCommand Saying(int ourTeam, VideoTrackletAssignment[] players, VideoTeamField[] fields) =>
            new(f.Squad.Id, f.Played.Id, [new ApplyVideoPart(f.Video.Id, ourTeam, players)], fields, false);

        // Aunque la petición diga que el nuestro es el rival, sus jugadores no van a nuestras fichas...
        Assert.Equal(ErrorCode.VideoAnalysisTrackletOtherTeam,
            (await Assert.ThrowsAsync<DomainException>(() => f.Apply(f.StaffUser).Handle(Saying(0, [new(900009, f.Pelayo.Id)], []), default))).Code);
        Assert.Equal(0, f.Saves);

        // ...y los datos de equipo se cuentan desde nuestro lado, que es lo que queda guardado.
        var result = await f.Apply(f.StaffUser).Handle(Saying(0, [], [VideoTeamField.Possession, VideoTeamField.Shots]), default);
        var team = f.TeamStats.Single();
        Assert.Equal((65, 7, 2), (team.PossessionPct, team.ShotsFor, team.ShotsAgainst));
        Assert.Equal(1, Assert.Single(result.Analysis.Videos).OurTeam);
    }

    [Fact]
    public async Task Nothing_is_applied_until_the_analysis_is_ready_or_for_a_match_not_played()
    {
        var f = new AnalysisProposalFixture();
        f.Analyses.Items.Add(MatchVideoAnalysis.Queue(f.Video, Now));

        Assert.Equal(ErrorCode.VideoAnalysisNotReady,
            (await Assert.ThrowsAsync<ConflictException>(() => f.Apply(f.StaffUser).Handle(f.Everything(), default))).Code);
        Assert.Equal(0, f.Saves);
    }
}
