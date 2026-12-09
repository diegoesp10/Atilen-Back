using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Performances;
using Atilen.Domain.Squads;
using Atilen.Domain.Teams;
using Atilen.Domain.Videos;

namespace Atilen.Domain.Tests;

public class VideoAnalysisTests
{
    private static MatchVideo Video() => MatchVideo.Upload(
        Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), VideoPart.Full,
        "Partido", "partido.mp4", "video/mp4", 2048, "file.mp4", TestData.Now);

    private static MatchVideo ReadyVideo()
    {
        var video = Video();
        video.StartProcessing(TestData.Now);
        video.KeepOriginal(5782, 1080, TestData.Now);
        return video;
    }

    private static VideoAnalysisOutcome Outcome(decimal ball = 62.5m, decimal calibrated = 81m) =>
        new("analysis/abc", "Ojeador", "0.1.0", "balon: afinados/balon.pt", """{"equipos":[],"jugadores":[]}""", 1500, ball, calibrated, 300, 100m, 62m);

    [Fact]
    public void Only_a_video_whose_file_will_not_change_is_analysed()
    {
        var uploaded = Video();
        Assert.False(MatchVideoAnalysis.CanAnalyze(uploaded));
        Assert.Equal(ErrorCode.VideoAnalysisVideoNotReady, Assert.Throws<DomainException>(() => MatchVideoAnalysis.Queue(uploaded, TestData.Now)).Code);

        uploaded.StartProcessing(TestData.Now);
        Assert.False(MatchVideoAnalysis.CanAnalyze(uploaded));

        // Con la compresión fallida se sigue sirviendo el original, que ya no cambia.
        uploaded.FailProcessing("ffmpeg devolvió 1", TestData.Now);
        Assert.True(MatchVideoAnalysis.CanAnalyze(uploaded));

        var ready = ReadyVideo();
        var analysis = MatchVideoAnalysis.Queue(ready, TestData.Now);
        Assert.Equal((ready.Id, ready.SquadId, ready.MatchId, VideoAnalysisStatus.Pending, 0), (analysis.VideoId, analysis.SquadId, analysis.MatchId, analysis.Status, analysis.Progress));

        ready.Delete(TestData.Now);
        Assert.False(MatchVideoAnalysis.CanAnalyze(ready));
        Assert.Equal(ErrorCode.VideoAlreadyDeleted, Assert.Throws<DomainException>(() => MatchVideoAnalysis.Queue(ready, TestData.Now)).Code);
    }

    [Fact]
    public void A_finished_analysis_keeps_the_proposal_and_how_much_it_can_be_trusted()
    {
        var analysis = MatchVideoAnalysis.Queue(ReadyVideo(), TestData.Now);
        Assert.Equal(ErrorCode.VideoAnalysisNotRunning, Assert.Throws<DomainException>(() => analysis.ReportProgress(10)).Code);

        analysis.Start(TestData.Now);
        analysis.ReportProgress(140);
        Assert.Equal((VideoAnalysisStatus.Running, 99, 1), (analysis.Status, analysis.Progress, analysis.Attempts));

        analysis.Complete(Outcome(), TestData.Now.AddMinutes(5));

        Assert.Equal((VideoAnalysisStatus.Ready, 100), (analysis.Status, analysis.Progress));
        Assert.Equal(("analysis/abc", "0.1.0", 1500, 62.5m, 81m, 300), (analysis.OutputPath, analysis.AnalyzerVersion, analysis.Frames, analysis.BallFramesPct, analysis.CalibratedFramesPct, analysis.AnalyzedSeconds));
        Assert.Equal("Ojeador 0.1.0", analysis.Analyzer);
        Assert.Equal((100m, 62m), (analysis.PitchLengthM, analysis.PitchWidthM));
        Assert.False(analysis.LowQuality);
        Assert.False(analysis.IsActive);
        Assert.Equal(ErrorCode.VideoAnalysisNotPending, Assert.Throws<DomainException>(() => analysis.Start(TestData.Now)).Code);
    }

    [Theory]
    [InlineData(19.3, 67.1, true)]
    [InlineData(60, 40, true)]
    [InlineData(35, 50, false)]
    public void Little_ball_or_little_calibration_marks_the_proposal_as_low_quality(double ball, double calibrated, bool low)
    {
        var analysis = MatchVideoAnalysis.Queue(ReadyVideo(), TestData.Now);
        analysis.Start(TestData.Now);
        analysis.Complete(Outcome((decimal)ball, (decimal)calibrated), TestData.Now);

        Assert.Equal(low, analysis.LowQuality);
    }

    [Fact]
    public void A_failed_analysis_says_why_and_can_be_asked_again()
    {
        var video = ReadyVideo();
        var analysis = MatchVideoAnalysis.Queue(video, TestData.Now);
        analysis.Start(TestData.Now);

        analysis.Fail(new VideoAnalysisFailure(new string('x', 2000), VideoAnalysisFailureCause.Crashed), TestData.Now);

        Assert.Equal(VideoAnalysisStatus.Failed, analysis.Status);
        Assert.Equal(MatchVideoAnalysis.MaxErrorLength, analysis.Error!.Length);
        Assert.Null(analysis.ProposalJson);

        analysis.Restart(video, TestData.Now.AddHours(1));
        Assert.Equal((VideoAnalysisStatus.Pending, 0, null), (analysis.Status, analysis.Attempts, analysis.Error));
        Assert.Equal(ErrorCode.VideoAnalysisAlreadyQueued, Assert.Throws<DomainException>(() => analysis.Restart(video, TestData.Now)).Code);
    }

    [Fact]
    public void Asking_again_forgets_the_previous_proposal_and_what_was_applied()
    {
        var video = ReadyVideo();
        var analysis = MatchVideoAnalysis.Queue(video, TestData.Now);
        analysis.Start(TestData.Now);
        analysis.Complete(Outcome(), TestData.Now);
        analysis.MarkApplied(1, """{"696":"00000000-0000-0000-0000-000000000001"}""", TestData.Now);
        Assert.Equal(1, analysis.OurTeam);
        Assert.NotNull(analysis.AppliedAt);

        analysis.Restart(video, TestData.Now.AddHours(1));

        Assert.Equal(VideoAnalysisStatus.Pending, analysis.Status);
        Assert.Null(analysis.ProposalJson);
        Assert.Null(analysis.BallFramesPct);
        Assert.Null(analysis.OurTeam);
        Assert.Null(analysis.AssignmentsJson);
        Assert.Null(analysis.AppliedAt);
    }

    [Fact]
    public void An_interrupted_analysis_goes_back_to_the_queue_without_counting_the_attempt()
    {
        var analysis = MatchVideoAnalysis.Queue(ReadyVideo(), TestData.Now);
        analysis.Start(TestData.Now);
        analysis.ReportProgress(40);

        analysis.Requeue();

        Assert.Equal((VideoAnalysisStatus.Pending, 0, 0), (analysis.Status, analysis.Attempts, analysis.Progress));
    }

    [Fact]
    public void A_running_analysis_paused_waits_with_its_analyzer_and_the_paused_time_is_counted()
    {
        var analysis = MatchVideoAnalysis.Queue(ReadyVideo(), TestData.Now);
        analysis.Start(TestData.Now, "EQUIPO-GPU:4242");
        analysis.ReportLive(40, "tracking", "{\"stage\":\"tracking\"}", TestData.Now.AddMinutes(9));

        analysis.Pause(TestData.Now.AddMinutes(10));
        Assert.Equal((VideoAnalysisStatus.Paused, true, true, 40), (analysis.Status, analysis.IsActive, analysis.IsWorking, analysis.Progress));

        // En pausa sigue latiendo y contando su estado; la cola no lo da por muerto.
        analysis.Beat(TestData.Now.AddMinutes(14));
        analysis.ReportLive(40, "tracking", "{\"stage\":\"tracking\",\"paused\":true}", TestData.Now.AddMinutes(14));
        Assert.False(analysis.LeaseExpired(TestData.Now.AddMinutes(20), TimeSpan.FromMinutes(10)));

        analysis.Resume(TestData.Now.AddMinutes(25));
        Assert.Equal((VideoAnalysisStatus.Running, 900, null), (analysis.Status, analysis.PausedSeconds, analysis.PausedAt));

        analysis.Pause(TestData.Now.AddMinutes(30));
        analysis.Complete(Outcome(), TestData.Now.AddMinutes(31));
        Assert.Equal((VideoAnalysisStatus.Ready, 960, null, null), (analysis.Status, analysis.PausedSeconds, analysis.PausedAt, analysis.LiveJson));
    }

    [Fact]
    public void A_queued_analysis_paused_is_not_started_and_goes_back_to_the_queue_when_resumed()
    {
        var analysis = MatchVideoAnalysis.Queue(ReadyVideo(), TestData.Now);

        analysis.Pause(TestData.Now.AddMinutes(1));
        Assert.Equal((VideoAnalysisStatus.Paused, true, false), (analysis.Status, analysis.IsActive, analysis.IsWorking));
        Assert.False(analysis.LeaseExpired(TestData.Now.AddDays(1), TimeSpan.FromMinutes(10)));
        Assert.Equal(ErrorCode.VideoAnalysisNotRunning, Assert.Throws<DomainException>(() => analysis.Beat(TestData.Now)).Code);

        analysis.Resume(TestData.Now.AddMinutes(2));
        Assert.Equal((VideoAnalysisStatus.Pending, 60), (analysis.Status, analysis.PausedSeconds));
    }

    [Fact]
    public void If_the_analyzer_goes_away_while_paused_it_stays_paused_and_starts_again_when_resumed()
    {
        var analysis = MatchVideoAnalysis.Queue(ReadyVideo(), TestData.Now);
        analysis.Start(TestData.Now, "EQUIPO-GPU:4242");
        analysis.ReportProgress(40);
        analysis.Pause(TestData.Now.AddMinutes(5));

        analysis.Requeue();

        Assert.Equal((VideoAnalysisStatus.Paused, null, 0, false), (analysis.Status, analysis.WorkerId, analysis.Progress, analysis.IsWorking));
        analysis.Resume(TestData.Now.AddMinutes(8));
        Assert.Equal(VideoAnalysisStatus.Pending, analysis.Status);
    }

    [Fact]
    public void Only_what_is_queued_or_running_can_be_paused_and_only_what_is_paused_resumed()
    {
        var analysis = MatchVideoAnalysis.Queue(ReadyVideo(), TestData.Now);
        Assert.Equal(ErrorCode.VideoAnalysisNotPaused, Assert.Throws<DomainException>(() => analysis.Resume(TestData.Now)).Code);

        analysis.Pause(TestData.Now);
        Assert.Equal(ErrorCode.VideoAnalysisNotPausable, Assert.Throws<DomainException>(() => analysis.Pause(TestData.Now)).Code);

        analysis.Cancel(TestData.Now.AddMinutes(1));
        Assert.Equal(ErrorCode.VideoAnalysisNotPausable, Assert.Throws<DomainException>(() => analysis.Pause(TestData.Now)).Code);
        Assert.Null(analysis.PausedAt);
    }

    [Fact]
    public void The_log_keeps_the_last_lines_in_one_line_each()
    {
        var analysis = MatchVideoAnalysis.Queue(ReadyVideo(), TestData.Now);
        analysis.Start(TestData.Now, "EQUIPO-GPU:4242");

        for (var i = 1; i <= MatchVideoAnalysis.MaxLogEntries + 5; i++)
            analysis.AddLog($"  Línea\n{i}  ", TestData.Now.AddSeconds(i));
        analysis.AddLog("   ", TestData.Now);
        analysis.AddLog(new string('x', 500), TestData.Now.AddMinutes(5));

        var log = analysis.Log;
        Assert.Equal(MatchVideoAnalysis.MaxLogEntries, log.Count);
        Assert.Equal("Línea 7", log[0].Text);
        Assert.Equal(MatchVideoAnalysis.MaxLogTextLength, log[^1].Text.Length);
        Assert.Equal(TestData.Now.AddSeconds(7), log[0].At);

        // Al volver a analizar se empieza de cero.
        analysis.Requeue();
        analysis.Start(TestData.Now.AddHours(1), "EQUIPO-GPU:4242");
        Assert.Empty(analysis.Log);
    }

    [Fact]
    public void The_running_analysis_keeps_a_lease_that_expires_without_heartbeat()
    {
        var analysis = MatchVideoAnalysis.Queue(ReadyVideo(), TestData.Now);
        analysis.Start(TestData.Now, "EQUIPO-GPU:4242");
        Assert.Equal(("EQUIPO-GPU:4242", TestData.Now), (analysis.WorkerId, analysis.HeartbeatAt));

        analysis.Beat(TestData.Now.AddMinutes(8));
        Assert.False(analysis.LeaseExpired(TestData.Now.AddMinutes(15), TimeSpan.FromMinutes(10)));
        Assert.True(analysis.LeaseExpired(TestData.Now.AddMinutes(19), TimeSpan.FromMinutes(10)));

        analysis.Complete(Outcome(), TestData.Now.AddMinutes(20));
        Assert.False(analysis.LeaseExpired(TestData.Now.AddDays(1), TimeSpan.FromMinutes(10)));
        Assert.Equal(ErrorCode.VideoAnalysisNotRunning, Assert.Throws<DomainException>(() => analysis.Beat(TestData.Now)).Code);
    }

    [Fact]
    public void A_dead_analyzer_counts_as_an_attempt_and_a_passing_failure_goes_back_to_the_queue()
    {
        var analysis = MatchVideoAnalysis.Queue(ReadyVideo(), TestData.Now);
        analysis.Start(TestData.Now, "A:1");

        analysis.Recover(maxAttempts: 2, TestData.Now);
        Assert.Equal((VideoAnalysisStatus.Pending, 1, null, null), (analysis.Status, analysis.Attempts, analysis.WorkerId, analysis.HeartbeatAt));

        analysis.Start(TestData.Now, "B:2");
        analysis.RetryLater(new VideoAnalysisFailure("Se cortó la base", VideoAnalysisFailureCause.Transient), TestData.Now);
        Assert.Equal((VideoAnalysisStatus.Pending, 2, "Se cortó la base", VideoAnalysisFailureCause.Transient),
            (analysis.Status, analysis.Attempts, analysis.Error, analysis.FailureCause));

        analysis.Start(TestData.Now, "B:2");
        analysis.Recover(maxAttempts: 2, TestData.Now);
        Assert.Equal((VideoAnalysisStatus.Failed, VideoAnalysisFailureCause.WorkerLost), (analysis.Status, analysis.FailureCause));
        Assert.Contains("ya no quedan reintentos", analysis.Error);
    }

    [Fact]
    public void Each_stage_keeps_what_it_took_without_the_pauses_and_a_failure_ends_in_the_stage_where_it_happened()
    {
        var t = TestData.Now;
        var analysis = MatchVideoAnalysis.Queue(ReadyVideo(), t);
        analysis.Start(t, "A:1");

        analysis.ReportLive(1, "models", null, t.AddSeconds(90));
        analysis.ReportLive(2, "models", null, t.AddSeconds(100));
        analysis.ReportLive(8, "tracking", null, t.AddSeconds(130));
        analysis.Pause(t.AddSeconds(200));
        // En pausa no corre el tiempo de la etapa.
        Assert.Equal([("download", 90, false), ("models", 40, false), ("tracking", 70, true)],
            analysis.StageTimes(t.AddSeconds(260)).Select(s => (s.Stage, s.Seconds, s.Current)));

        analysis.Resume(t.AddSeconds(260));
        analysis.Fail(new VideoAnalysisFailure("El analizador devolvió 1", VideoAnalysisFailureCause.Crashed, "Ojeador", "2.4.0"), t.AddSeconds(500));

        Assert.Equal([("download", 90, false), ("models", 40, false), ("tracking", 310, false)],
            analysis.StageTimes(t.AddSeconds(900)).Select(s => (s.Stage, s.Seconds, s.Current)));
        Assert.Equal((VideoAnalysisStatus.Failed, VideoAnalysisFailureCause.Crashed, "Ojeador 2.4.0"), (analysis.Status, analysis.FailureCause, analysis.Analyzer));
    }

    [Fact]
    public void A_new_attempt_or_asking_again_starts_the_times_and_the_cause_from_scratch()
    {
        var t = TestData.Now;
        var video = ReadyVideo();
        var analysis = MatchVideoAnalysis.Queue(video, t);
        analysis.Start(t, "A:1");
        analysis.ReportLive(5, "models", null, t.AddSeconds(30));

        analysis.RetryLater(new VideoAnalysisFailure("Se cortó la red", VideoAnalysisFailureCause.Transient), t.AddSeconds(60));
        Assert.Equal((VideoAnalysisStatus.Pending, VideoAnalysisFailureCause.Transient), (analysis.Status, analysis.FailureCause));
        Assert.Equal([("download", 30), ("models", 30)], analysis.StageTimes(t.AddMinutes(1)).Select(s => (s.Stage, s.Seconds)));

        analysis.Start(t.AddMinutes(5), "A:1");
        Assert.Null(analysis.FailureCause);
        Assert.Equal([("download", 10, true)], analysis.StageTimes(t.AddMinutes(5).AddSeconds(10)).Select(s => (s.Stage, s.Seconds, s.Current)));

        analysis.Fail(new VideoAnalysisFailure("Colgado", VideoAnalysisFailureCause.Hung, "Ojeador", "2.4.0"), t.AddMinutes(6));
        analysis.Restart(video, t.AddMinutes(10));
        Assert.Equal((null, null), (analysis.FailureCause, analysis.Analyzer));
        Assert.Empty(analysis.StageTimes(t.AddMinutes(11)));
    }

    [Fact]
    public void A_lost_worker_closes_its_stage_at_its_last_heartbeat()
    {
        var t = TestData.Now;
        var analysis = MatchVideoAnalysis.Queue(ReadyVideo(), t);
        analysis.Start(t, "A:1");
        analysis.ReportLive(10, "tracking", null, t.AddMinutes(2));
        analysis.Beat(t.AddMinutes(12));

        analysis.Recover(maxAttempts: 1, t.AddMinutes(30));

        Assert.Equal((VideoAnalysisStatus.Failed, VideoAnalysisFailureCause.WorkerLost), (analysis.Status, analysis.FailureCause));
        Assert.Equal([("download", 120), ("tracking", 600)], analysis.StageTimes(t.AddMinutes(30)).Select(s => (s.Stage, s.Seconds)));
    }

    [Fact]
    public void A_long_error_output_keeps_its_beginning_and_its_end_and_never_splits_a_character()
    {
        // Un emoji justo en cada corte: no se parte (si no, el JSON de la respuesta no se podría escribir).
        var text = "Cargando" + new string('a', 16_375) + "😀" + new string('b', 300_000) + "😀" + new string('c', 245_663) + "RuntimeError: CUDA out of memory\n\n";

        var clipped = VideoAnalysisDiagnostics.Clip(text);

        Assert.True(clipped.Length <= VideoAnalysisDiagnostics.MaxTextLength);
        Assert.StartsWith("Cargando", clipped);
        Assert.EndsWith("RuntimeError: CUDA out of memory", clipped);
        Assert.Contains("caracteres sin guardar", clipped);
        _ = new System.Text.UTF8Encoding(false, throwOnInvalidBytes: true).GetBytes(clipped);
        Assert.Equal("corto", VideoAnalysisDiagnostics.Clip("corto\n\n"));
        Assert.Equal("", VideoAnalysisDiagnostics.Clip(null));
        Assert.Throws<DomainException>(() => new VideoAnalysisDiagnostics(Guid.NewGuid(), 1, "   ", TestData.Now));
    }

    [Fact]
    public void Only_what_is_queued_or_running_can_be_cancelled_and_then_asked_again()
    {
        var video = ReadyVideo();
        var analysis = MatchVideoAnalysis.Queue(video, TestData.Now);
        analysis.Cancel(TestData.Now);
        Assert.Equal((VideoAnalysisStatus.Cancelled, false), (analysis.Status, analysis.IsActive));
        Assert.Equal(ErrorCode.VideoAnalysisNotActive, Assert.Throws<DomainException>(() => analysis.Cancel(TestData.Now)).Code);

        analysis.Restart(video, TestData.Now.AddMinutes(1));
        analysis.Start(TestData.Now.AddMinutes(1), "A:1");
        analysis.Cancel(TestData.Now.AddMinutes(2));
        Assert.Equal((VideoAnalysisStatus.Cancelled, null, null), (analysis.Status, analysis.WorkerId, analysis.HeartbeatAt));
    }

    [Fact]
    public void A_file_that_could_not_be_read_whole_lowers_the_quality()
    {
        var analysis = MatchVideoAnalysis.Queue(ReadyVideo(), TestData.Now);
        analysis.Start(TestData.Now);
        analysis.Complete(Outcome() with { ReadFramesPct = 90m }, TestData.Now);

        Assert.Equal(90m, analysis.ReadFramesPct);
        Assert.True(analysis.LowQuality);
    }

    [Fact]
    public void Only_a_ready_proposal_is_applied_and_the_team_is_one_of_the_two_detected()
    {
        var analysis = MatchVideoAnalysis.Queue(ReadyVideo(), TestData.Now);
        Assert.Equal(ErrorCode.VideoAnalysisNotReady, Assert.Throws<DomainException>(() => analysis.MarkApplied(0, "{}", TestData.Now)).Code);

        analysis.Start(TestData.Now);
        analysis.Complete(Outcome(), TestData.Now);
        Assert.Equal(ErrorCode.VideoAnalysisTeamInvalid, Assert.Throws<DomainException>(() => analysis.MarkApplied(2, "{}", TestData.Now)).Code);
    }
}

public class TeamPitchTests
{
    [Fact]
    public void The_club_notes_the_pitch_measures_and_the_federation_profile_does_not_erase_them()
    {
        var team = Team.Create("CD Vallobín", "VAL", null);
        Assert.True(team.Profile.IsEmpty);

        team.SetPitch(98.46m, 62m);

        Assert.Equal((98.5m, 62m), (team.Profile.PitchLengthM, team.Profile.PitchWidthM));
        Assert.True(team.Profile.HasPitch);
        Assert.False(team.Profile.IsEmpty);

        team.UpdateProfile(new TeamProfile { Ground = "El Vallobín", GroundSurface = "Hierba artificial" }, TestData.Now);

        Assert.Equal(("El Vallobín", 98.5m, 62m), (team.Profile.Ground, team.Profile.PitchLengthM, team.Profile.PitchWidthM));

        team.SetPitch(null, null);
        Assert.False(team.Profile.HasPitch);
        Assert.Equal("Hierba artificial", team.Profile.GroundSurface);
    }

    [Theory]
    [InlineData(100, null)]
    [InlineData(null, 62)]
    [InlineData(59, 62)]
    [InlineData(131, 62)]
    [InlineData(100, 34)]
    [InlineData(100, 91)]
    public void Pitch_measures_go_together_and_within_what_a_football_pitch_can_be(int? length, int? width)
    {
        var team = Team.Create("CD Vallobín", "VAL", null);

        Assert.Throws<DomainException>(() => team.SetPitch(length, width));
        Assert.False(team.Profile.HasPitch);
    }
}

public class TeamGoalKicksTests
{
    [Fact]
    public void Goal_kicks_are_part_of_the_team_data()
    {
        var (squad, coachId) = TestData.NewSquad();
        var match = TestData.PlayedMatch();
        var data = new TeamMatchStatsData(55, 6, 3, 12, 7, 5, 2, 2, 1, 11, 14, 1, 0, null) { GoalKicksFor = 8, GoalKicksAgainst = 11 };

        var stats = TeamMatchStats.Record(squad, match, SquadEditor.Coach(coachId), data, TestData.Now);

        Assert.Equal((8, 11), (stats.GoalKicksFor, stats.GoalKicksAgainst));
        Assert.Throws<DomainException>(() => stats.Update(squad, match, SquadEditor.Coach(coachId), data with { GoalKicksFor = -1 }, TestData.Now));
    }
}
