using Atilen.Application.Common;
using Atilen.Application.Videos.Analysis;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Videos;
using static Atilen.Application.Tests.VideoAnalysis.AnalysisProposalFixture;

namespace Atilen.Application.Tests.VideoAnalysis;

// Pedir y cancelar el análisis: cuándo se puede, qué se olvida al pedirlo otra vez y el aviso sin analizador.
public class AnalysisRequestTests
{
    [Fact]
    public async Task The_staff_is_told_when_no_analyzer_is_running()
    {
        var f = new AnalysisProposalFixture();
        Assert.False((await f.Get(f.StaffUser).Handle(new(f.Squad.Id, f.Played.Id), default)).AnalyzerOnline);

        f.Heartbeats.LastSeen = DateTimeOffset.UtcNow.AddSeconds(-40);
        var online = await f.Get(f.StaffUser).Handle(new(f.Squad.Id, f.Played.Id), default);
        Assert.True(online.AnalyzerOnline);
        Assert.Equal(f.Heartbeats.LastSeen, online.AnalyzerSeenAt);

        // Tres minutos sin latido: el analizador se paró (o se colgó el equipo).
        f.Heartbeats.LastSeen = DateTimeOffset.UtcNow.AddMinutes(-3);
        Assert.False((await f.Get(f.StaffUser).Handle(new(f.Squad.Id, f.Played.Id), default)).AnalyzerOnline);
    }

    [Fact]
    public async Task The_staff_cancels_what_is_queued_and_only_what_is_queued_or_running()
    {
        var f = new AnalysisProposalFixture();
        var notActive = await Assert.ThrowsAsync<ConflictException>(() => f.Cancel(f.StaffUser).Handle(new(f.Squad.Id, f.Played.Id, null), default));
        Assert.Equal(ErrorCode.VideoAnalysisNotActive, notActive.Code);

        await f.Request(f.StaffUser).Handle(new(f.Squad.Id, f.Played.Id, f.Video.Id), default);
        Assert.Equal(ErrorCode.SquadStaffOnly, (await Assert.ThrowsAsync<ForbiddenException>(() => f.Cancel(new Admin(Guid.NewGuid())).Handle(new(f.Squad.Id, f.Played.Id, null), default))).Code);

        var cancelled = await f.Cancel(f.StaffUser).Handle(new(f.Squad.Id, f.Played.Id, f.Video.Id), default);

        Assert.Equal(VideoAnalysisState.Cancelled, Assert.Single(cancelled.Videos).State);
        Assert.Equal(VideoAnalysisStatus.Cancelled, f.Analysis.Status);
        // Se puede volver a pedir.
        var again = await f.Request(f.StaffUser).Handle(new(f.Squad.Id, f.Played.Id, f.Video.Id), default);
        Assert.Equal(VideoAnalysisState.Pending, Assert.Single(again.Videos).State);
        await Assert.ThrowsAsync<NotFoundException>(() => f.Cancel(f.StaffUser).Handle(new(f.Squad.Id, f.Played.Id, Guid.NewGuid()), default));
    }

    [Fact]
    public async Task A_video_still_being_compressed_waits_and_no_video_means_an_empty_list()
    {
        var f = new AnalysisProposalFixture();
        f.Videos.Items.Clear();
        Assert.Empty((await f.Get(f.StaffUser).Handle(new(f.Squad.Id, f.Played.Id), default)).Videos);

        var uploading = MatchVideo.Upload(f.Squad.Id, f.Team.Id, f.Played.Id, f.Squad.SeasonId, null, VideoPart.Full, "Partido", "partido.mp4", "video/mp4",
            50_000_000, "original.mp4", Now, f.Club.Id);
        f.Videos.Items.Add(uploading);

        Assert.Equal(VideoAnalysisState.WaitingForVideo, Assert.Single((await f.Get(f.StaffUser).Handle(new(f.Squad.Id, f.Played.Id), default)).Videos).State);
        var error = await Assert.ThrowsAsync<ConflictException>(() => f.Request(f.StaffUser).Handle(new(f.Squad.Id, f.Played.Id, null), default));
        Assert.Equal(ErrorCode.VideoAnalysisVideoNotReady, error.Code);
    }

    [Fact]
    public async Task Asking_again_forgets_the_old_proposal_and_is_refused_while_queued_or_disabled()
    {
        var f = new AnalysisProposalFixture();
        f.Analyzed();

        var requested = await f.Request(f.StaffUser).Handle(new(f.Squad.Id, f.Played.Id, f.Video.Id), default);

        Assert.Equal(VideoAnalysisState.Pending, Assert.Single(requested.Videos).State);
        Assert.Empty(requested.Videos[0].Players);
        Assert.Null(f.Analysis.ProposalJson);
        Assert.Equal(VideoAnalysisStatus.Pending, f.Analysis.Status);

        Assert.Equal(ErrorCode.VideoAnalysisAlreadyQueued,
            (await Assert.ThrowsAsync<ConflictException>(() => f.Request(f.StaffUser).Handle(new(f.Squad.Id, f.Played.Id, f.Video.Id), default))).Code);
        Assert.Equal(ErrorCode.VideoNotFound,
            (await Assert.ThrowsAsync<NotFoundException>(() => f.Request(f.StaffUser).Handle(new(f.Squad.Id, f.Played.Id, Guid.NewGuid()), default))).Code);

        var disabled = new AnalysisProposalFixture(enabled: false);
        Assert.False((await disabled.Get(disabled.StaffUser).Handle(new(disabled.Squad.Id, disabled.Played.Id), default)).Enabled);
        Assert.Equal(ErrorCode.VideoAnalysisDisabled,
            (await Assert.ThrowsAsync<ConflictException>(() => disabled.Request(disabled.StaffUser).Handle(new(disabled.Squad.Id, disabled.Played.Id, null), default))).Code);
    }
}
