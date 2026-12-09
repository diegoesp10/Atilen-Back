using Atilen.Application.Squads.MatchSheet;
using Atilen.Application.Squads.TeamStats;
using Atilen.Application.Videos.Analysis;
using Atilen.Domain.OfficialSheets;

namespace Atilen.Application.Tests.VideoAnalysis;

public class VideoSheetMergeTests
{
    private static readonly TeamMatchStatsInput Empty = TeamMatchStatsInput.From(null);
    private static readonly VideoTeamField[] AllFields = Enum.GetValues<VideoTeamField>();

    [Fact]
    public void Team_data_is_taken_from_the_side_the_staff_says_is_theirs()
    {
        var proposal = VideoProposal.Parse(VideoAnalysisSamples.Proposal);

        var asGrey = VideoSheetMerge.Totals([new VideoPartSelection(proposal, 0, 300)]);
        var asWhite = VideoSheetMerge.Totals([new VideoPartSelection(proposal, 1, 300)]);

        Assert.Equal(new VideoTeamTotals(38, 4, 9, 2, 5, 3, 1, 11, 14, 6, 4), asGrey);
        Assert.Equal(new VideoTeamTotals(62, 9, 4, 5, 2, 1, 3, 14, 11, 4, 6), asWhite);
    }

    [Fact]
    public void Two_halves_add_up_and_possession_is_weighted_by_what_was_analysed()
    {
        var first = VideoProposal.Parse(VideoAnalysisSamples.Proposal);
        var second = VideoProposal.Parse(VideoAnalysisSamples.Proposal.Replace("\"possessionPct\": 38", "\"possessionPct\": 60"));

        // En la segunda parte los equipos cambian de campo, pero el analizador puede numerarlos igual o al revés: lo dice el técnico.
        var totals = VideoSheetMerge.Totals([new VideoPartSelection(first, 0, 2700), new VideoPartSelection(second, 0, 900)]);

        Assert.Equal(44, totals.PossessionPct);
        Assert.Equal((8, 18, 6, 2), (totals.ShotsFor, totals.ShotsAgainst, totals.CornersFor, totals.CornersAgainst));
    }

    [Fact]
    public void Low_confidence_possession_is_shown_but_never_taken_to_the_sheet()
    {
        var low = VideoProposal.Parse(VideoAnalysisSamples.Proposal.Replace("\"possessionConfidence\": \"media\"", "\"possessionConfidence\": \"baja\""));
        var fine = VideoProposal.Parse(VideoAnalysisSamples.Proposal.Replace("\"possessionPct\": 38", "\"possessionPct\": 60"));

        Assert.Equal((38, VideoPossessionConfidence.Low), (low.Team(0)!.PossessionPct, low.Team(0)!.PossessionConfidence));
        Assert.Null(low.Team(0)!.UsablePossessionPct);
        Assert.Null(VideoSheetMerge.Totals([new VideoPartSelection(low, 0, 2700)]).PossessionPct);
        // Con otra parte fiable, la media sale solo de esa.
        Assert.Equal(60, VideoSheetMerge.Totals([new VideoPartSelection(low, 0, 2700), new VideoPartSelection(fine, 0, 900)]).PossessionPct);
        // Lo demás de la parte floja sí se suma.
        Assert.Equal(8, VideoSheetMerge.Totals([new VideoPartSelection(low, 0, 2700), new VideoPartSelection(fine, 0, 900)]).ShotsFor);
    }

    [Fact]
    public void Only_the_accepted_fields_are_written_and_an_empty_sheet_is_never_a_conflict()
    {
        var video = new VideoTeamTotals(38, 4, 9, 2, 5, 3, 1, 11, 14, 6, 4);
        var overwritten = new List<string>();
        var written = 0;

        var merged = VideoSheetMerge.MergeTeam(Empty, video, [VideoTeamField.Possession, VideoTeamField.Corners, VideoTeamField.GoalKicks], overwritten, ref written);

        Assert.Equal((38, 3, 1, 6, 4), (merged.PossessionPct, merged.CornersFor, merged.CornersAgainst, merged.GoalKicksFor, merged.GoalKicksAgainst));
        Assert.Equal((0, 0, 0), (merged.ShotsFor, merged.ShotsOnTargetFor, merged.ThrowInsFor));
        Assert.Empty(overwritten);
        Assert.Equal(5, written);
    }

    [Fact]
    public void What_the_staff_already_wrote_is_reported_before_it_is_replaced_and_a_zero_never_erases_it()
    {
        var current = Empty with { PossessionPct = 55, ShotsFor = 7, ShotsAgainst = 9, CornersFor = 2, FoulsCommitted = 12, Notes = "Presión alta" };
        var video = new VideoTeamTotals(38, 4, 9, 2, 5, 0, 1, 11, 14, 6, 4);
        var overwritten = new List<string>();
        var written = 0;

        var merged = VideoSheetMerge.MergeTeam(current, video, AllFields, overwritten, ref written);

        Assert.Equal(["posesión (55 → 38)", "tiros (7 → 4)"], overwritten);
        Assert.Equal((38, 4, 9), (merged.PossessionPct, merged.ShotsFor, merged.ShotsAgainst));
        // El vídeo no vio córners nuestros: se queda lo apuntado. Lo que no sale del vídeo ni se toca.
        Assert.Equal(2, merged.CornersFor);
        Assert.Equal((12, "Presión alta"), (merged.FoulsCommitted, merged.Notes));
    }

    [Fact]
    public void Fouls_and_offsides_are_read_from_both_sides()
    {
        var proposal = VideoProposal.Parse("""
            {"equipos": [{"id": 0, "teamStats": {"foulsCommitted": 3, "offsidesFor": 1}}, {"id": 1, "teamStats": {"foulsCommitted": 5, "offsidesFor": 2}}],
             "jugadores": [{"tracklet": 7, "equipo": 0, "propuesta": {"fouls": 2, "foulsReceived": 1, "offsides": 1}}]}
            """);

        // Las faltas que recibimos son las que comete el rival, y sus fueras de juego, los que le pitan a él.
        var totals = VideoSheetMerge.Totals([new VideoPartSelection(proposal, 0, 300)]);
        Assert.Equal((3, 5, 1, 2), (totals.FoulsCommitted, totals.FoulsReceived, totals.OffsidesFor, totals.OffsidesAgainst));
        var actions = proposal.Players.Single().Actions;
        Assert.Equal((2, 1, 1, true), (actions.Fouls, actions.FoulsReceived, actions.Offsides, actions.HasSheetData));

        var overwritten = new List<string>();
        var written = 0;
        var merged = VideoSheetMerge.MergeTeam(Empty with { FoulsCommitted = 4 }, totals, [VideoTeamField.Fouls, VideoTeamField.Offsides], overwritten, ref written);
        Assert.Equal((3, 5, 1, 2), (merged.FoulsCommitted, merged.FoulsReceived, merged.OffsidesFor, merged.OffsidesAgainst));
        Assert.Equal(["faltas cometidas (4 → 3)"], overwritten);
        Assert.Equal(4, written);
    }

    [Fact]
    public void With_the_closed_official_sheet_minutes_start_goals_and_cards_are_its_own()
    {
        var id = Guid.NewGuid();
        var overwritten = new List<string>();

        // Titular sin cambio: el partido entero aunque el vídeo solo lo viera 20 minutos; los goles, los del acta (uno de
        // penalti), no los que cuenta el vídeo. Las acciones y las faltas sí son del vídeo.
        var video = new VideoPlayerActions(3, 2, 3, 0, 4, 1, 10, 12, 30, Fouls: 2);
        var line = VideoSheetMerge.MergeLine(id, "Pelayo", null, video, 20, overwritten, OfficialLine(true, 0, null, 90, goals: 1, penaltyGoals: 1, yellow: 1))!;
        Assert.Equal((true, 90, 2, 1, false), (line.Started, line.MinutesPlayed, line.Goals, line.YellowCards, line.RedCard));
        Assert.Equal((3, 2, 4, 2), (line.Shots, line.ShotsOnTarget, line.Recoveries, line.Fouls));
        Assert.Empty(overwritten);

        // Sin nada del vídeo la línea sale igual del acta: no salir en el vídeo no es no jugar.
        var unseen = VideoSheetMerge.MergeLine(id, "Pelayo", null, VideoPlayerActions.None, 0, overwritten, OfficialLine(false, 60, null, 30))!;
        Assert.Equal((false, 30, 0), (unseen.Started, unseen.MinutesPlayed, unseen.Shots));

        // Lo que ya estaba apuntado distinto se avisa antes de cambiarlo.
        VideoSheetMerge.MergeLine(id, "Pelayo", unseen with { MinutesPlayed = 35, Started = true, Goals = 1 }, VideoPlayerActions.None, 0, overwritten, OfficialLine(false, 60, null, 30));
        Assert.Equal(["minutos de Pelayo (35 → 30)", "titular de Pelayo (sí → no)", "goles de Pelayo (1 → 0)"], overwritten);

        // Con dos amarillas, la roja (el acta interna la exige).
        Assert.True(VideoSheetMerge.MergeLine(id, "Pelayo", null, VideoPlayerActions.None, 0, [], OfficialLine(true, 0, 70, 70, yellow: 2))!.RedCard);
        // Convocado sin jugar: sin vídeo no hay línea.
        Assert.Null(VideoSheetMerge.MergeLine(id, "Pelayo", null, VideoPlayerActions.None, 0, overwritten, OfficialLine(false, null, null, 0)));
    }

    private static OfficialSheetLine OfficialLine(bool started, int? minuteIn, int? minuteOut, int minutes, int goals = 0, int penaltyGoals = 0, int yellow = 0)
    {
        var sheet = OfficialMatchSheet.Create(Guid.NewGuid(), "test", "1", null, DateTimeOffset.UtcNow);
        sheet.Apply(new OfficialSheetData(null, "CD Vallobín", "Real Titánico", 2, 0,
            [new(MatchSide.Home, 9, "FERNANDEZ, PELAYO", started, minuteIn, minuteOut, minutes, goals, penaltyGoals, 0, yellow, yellow >= 2)], []), DateTimeOffset.UtcNow);
        return sheet.Lines.Single();
    }

    [Fact]
    public void A_player_without_line_gets_one_with_the_minutes_he_was_seen()
    {
        var id = Guid.NewGuid();
        var overwritten = new List<string>();

        var line = VideoSheetMerge.MergeLine(id, "Pelayo", null, new VideoPlayerActions(3, 2, 1, 0, 4, 5, 18, 23, 31), 14, overwritten)!;

        Assert.Equal((true, false, 14), (line.Played, line.Started, line.MinutesPlayed));
        Assert.Equal((3, 2, 1, 4, 5, 18, 23), (line.Shots, line.ShotsOnTarget, line.Goals, line.Recoveries, line.BallLosses, line.PassesCompleted, line.PassesAttempted));
        Assert.Empty(overwritten);
        line.ToStats().EnsureValid();
    }

    [Fact]
    public void An_existing_line_keeps_what_the_video_does_not_know_and_reports_what_changes()
    {
        var id = Guid.NewGuid();
        var current = new MatchSheetEntryInput(id, true, true, 90, Goals: 2, Assists: 1, Shots: 5, ShotsOnTarget: 3, KeyPasses: 2, Tackles: 4,
            Interceptions: 1, Saves: 0, YellowCards: 1, RedCard: false, Notes: "Muy activo", Fouls: 2);
        var overwritten = new List<string>();

        var line = VideoSheetMerge.MergeLine(id, "Pelayo", current, new VideoPlayerActions(3, 1, 0, 0, 4, 0, 18, 23, 31), 14, overwritten)!;

        // Los goles no se tocan (el vídeo no vio ninguno), los tiros van con sus tiros a puerta y los minutos son los del acta.
        Assert.Equal((90, true, 2, 1, 3, 1), (line.MinutesPlayed, line.Started, line.Goals, line.Assists, line.Shots, line.ShotsOnTarget));
        Assert.Equal((4, 18, 23, 4, 1, "Muy activo"), (line.Recoveries, line.PassesCompleted, line.PassesAttempted, line.Tackles, line.YellowCards, line.Notes));
        Assert.Equal(["tiros de Pelayo (5 → 3)", "tiros a puerta de Pelayo (3 → 1)"], overwritten);
        line.ToStats().EnsureValid();
    }

    [Fact]
    public void Goals_from_the_video_only_fill_a_line_without_goals()
    {
        var id = Guid.NewGuid();
        var scorer = new MatchSheetEntryInput(id, true, true, 90, Goals: 2, 0, 0, 0, 0, 0, 0, 0, 0, false, null);
        var overwritten = new List<string>();

        var kept = VideoSheetMerge.MergeLine(id, "Pelayo", scorer, VideoPlayerActions.None with { Goals = 1, Recoveries = 3 }, 9, overwritten)!;
        var filled = VideoSheetMerge.MergeLine(id, "Pelayo", scorer with { Goals = 0 }, VideoPlayerActions.None with { Goals = 1 }, 9, overwritten)!;

        Assert.Equal((2, 3), (kept.Goals, kept.Recoveries));
        Assert.Equal(1, filled.Goals);
        Assert.Empty(overwritten);
    }

    [Fact]
    public void Nothing_is_written_for_a_player_the_video_saw_without_actions_or_with_the_same_ones()
    {
        var id = Guid.NewGuid();
        var same = new MatchSheetEntryInput(id, true, true, 90, 0, 0, 3, 2, 0, 0, 0, 0, 0, false, null);

        Assert.Null(VideoSheetMerge.MergeLine(id, "Pelayo", null, VideoPlayerActions.None with { Touches = 6 }, 9, []));
        Assert.Null(VideoSheetMerge.MergeLine(id, "Pelayo", same, VideoPlayerActions.None with { Shots = 3, ShotsOnTarget = 2 }, 9, []));
    }
}
