using Atilen.Application.Common;
using Atilen.Application.Squads.MatchSheet;
using Atilen.Application.Videos.Analysis;
using Atilen.Domain.Clubs;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Videos;
using static Atilen.Application.Tests.VideoAnalysis.AnalysisProposalFixture;

namespace Atilen.Application.Tests.VideoAnalysis;

// Quién ve la propuesta y quién la pide, la cancela o la vuelca: el cuerpo técnico vigente; el club y el administrador
// solo la consultan.
public class ProposalAccessTests
{
    [Fact]
    public async Task The_admin_only_looks_and_strangers_see_nothing()
    {
        var f = new AnalysisProposalFixture();
        f.Analyzed();
        var admin = new Admin(Guid.NewGuid());
        var other = Club.Register(Guid.NewGuid(), "Real Titánico", Now);
        other.AddTeam(f.Rival.Id, Now);
        f.OtherClubs.Add(other);
        var stranger = new User(ClubId: other.Id, UserId: other.UserId);

        var seen = await f.Get(admin).Handle(new(f.Squad.Id, f.Played.Id), default);
        Assert.False(seen.CanManage);
        Assert.Equal(VideoAnalysisState.Ready, Assert.Single(seen.Videos).State);
        // Quién analizó lo ve todo el que ve la propuesta; con qué modelos, solo el administrador.
        Assert.Equal(("Ojeador", "0.1.0", "Balón: afinados/balon.pt"), (seen.Videos[0].AnalyzerName, seen.Videos[0].AnalyzerVersion, seen.Videos[0].Weights));
        var staff = Assert.Single((await f.Get(f.StaffUser).Handle(new(f.Squad.Id, f.Played.Id), default)).Videos);
        Assert.Equal(("Ojeador", "0.1.0", (string?)null), (staff.AnalyzerName, staff.AnalyzerVersion, staff.Weights));
        Assert.Equal([0xFF, 0xD8, 0xFF, 0xD9], (await f.Crop(admin).Handle(new(f.Squad.Id, f.Played.Id, 696, null), default)).Content);

        Assert.Equal(ErrorCode.SquadStaffOnly, (await Assert.ThrowsAsync<ForbiddenException>(() => f.Request(admin).Handle(new(f.Squad.Id, f.Played.Id, null), default))).Code);
        Assert.Equal(ErrorCode.SquadStaffOnly, (await Assert.ThrowsAsync<ForbiddenException>(() => f.Apply(admin).Handle(f.Everything(), default))).Code);
        Assert.Equal(ErrorCode.SquadManagersOnly, (await Assert.ThrowsAsync<ForbiddenException>(() => f.Get(stranger).Handle(new(f.Squad.Id, f.Played.Id), default))).Code);
        Assert.Equal(ErrorCode.SquadManagersOnly, (await Assert.ThrowsAsync<ForbiddenException>(() => f.Crop(stranger).Handle(new(f.Squad.Id, f.Played.Id, 696, null), default))).Code);
        Assert.Equal(0, f.Saves);
    }

    [Fact]
    public async Task The_club_of_the_team_consults_the_analysis_but_only_the_staff_asks_cancels_or_applies_it()
    {
        var f = new AnalysisProposalFixture();
        f.Analyzed();

        var seen = await f.Get(f.ClubUser).Handle(new(f.Squad.Id, f.Played.Id), default);

        Assert.False(seen.CanManage);
        Assert.Equal(VideoAnalysisState.Ready, Assert.Single(seen.Videos).State);
        Assert.Equal([696, 781, 12], seen.Videos[0].Players.Select(p => p.Tracklet));
        Assert.True((await f.Get(f.StaffUser).Handle(new(f.Squad.Id, f.Played.Id), default)).CanManage);

        Assert.Equal(ErrorCode.SquadClubReadOnly, (await Assert.ThrowsAsync<ForbiddenException>(() => f.Request(f.ClubUser).Handle(new(f.Squad.Id, f.Played.Id, f.Video.Id), default))).Code);
        Assert.Equal(ErrorCode.SquadClubReadOnly, (await Assert.ThrowsAsync<ForbiddenException>(() => f.Cancel(f.ClubUser).Handle(new(f.Squad.Id, f.Played.Id, f.Video.Id), default))).Code);
        Assert.Equal(ErrorCode.SquadClubReadOnly, (await Assert.ThrowsAsync<ForbiddenException>(() => f.Apply(f.ClubUser).Handle(f.Everything(), default))).Code);
        Assert.Equal(ErrorCode.SquadClubReadOnly, (await Assert.ThrowsAsync<ForbiddenException>(() =>
            f.Record(f.ClubUser).Handle(new RecordMatchSheetCommand(f.Squad.Id, f.Played.Id, [PlayedLine(f.Pelayo.Id)]), default))).Code);

        Assert.Equal(0, f.Saves);
        Assert.Empty(f.Performances);
        Assert.Empty(f.TeamStats);
        Assert.Equal(VideoAnalysisStatus.Ready, f.Analysis.Status);
        Assert.Null(f.Analysis.AppliedAt);
    }
}
