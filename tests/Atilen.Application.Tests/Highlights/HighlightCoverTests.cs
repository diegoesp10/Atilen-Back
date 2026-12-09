using Atilen.Application.Common;
using Atilen.Application.Highlights;
using Atilen.Domain.Alerts;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Licensing;
using Atilen.Domain.Players;
using Atilen.Domain.Squads;
using Atilen.Domain.Teams;

namespace Atilen.Application.Tests.Highlights;

// Quién cubre cada jugada: el espacio del club, la licencia propia del jugador y qué pasa cuando cambia de equipo o
// deja el club.
public class HighlightCoverTests
{
    [Fact]
    public async Task The_club_space_counts_the_highlight_clips()
    {
        var f = new HighlightFixture { Stored = StorageUnits.Gb(10) };
        await f.Create(f.CoachUser);
        f.Render(f.Clips.Items.Single(), "clubs/cd-vallobin/jugadas/golazo.mp4", sizeBytes: StorageUnits.Gb(1));

        var summary = await f.Space.DescribeAsync(f.Club, f.License, default);

        Assert.Equal(StorageUnits.Gb(11), summary.UsedBytes);
    }

    [Fact]
    public async Task The_club_covers_a_few_plays_per_player_and_his_own_license_the_rest()
    {
        var f = new HighlightFixture(perPlayer: 2);
        await f.Create(f.PelayoUser, start: 100, end: 110);
        await f.Create(f.PelayoUser, start: 200, end: 210);

        var full = await Assert.ThrowsAsync<ConflictException>(() => f.Create(f.PelayoUser, start: 300, end: 310));
        Assert.Equal(ErrorCode.HighlightClubQuotaFull, full.Code);
        Assert.Equal(new HighlightQuotaDto(2, 200, "CD Vallobín", 2, 2, false, false), await f.Quota(f.PelayoUser));

        f.GiveOwnLicense(f.PelayoAccount);
        var own = await f.Create(f.PelayoUser, start: 300, end: 310);

        Assert.Null(own.CoveredBy);
        Assert.All(f.Highlights.Items.Where(h => h.Id != own.Id), h => Assert.Equal(f.Club.Id, h.CoveredByClubId));
        Assert.Equal(new HighlightQuotaDto(3, 200, "CD Vallobín", 2, 2, true, true), await f.Quota(f.PelayoUser));
    }

    [Fact]
    public async Task What_his_own_license_covers_does_not_take_club_space()
    {
        var f = new HighlightFixture(perPlayer: 0) { Stored = StorageUnits.Gb(50) };
        f.GiveOwnLicense(f.PelayoAccount);

        await f.Create(f.PelayoUser);
        f.Render(f.Clips.Items.Single(), "clubs/cd-vallobin/jugadas/golazo.mp4", sizeBytes: StorageUnits.Gb(1));

        Assert.Equal(StorageUnits.Gb(50), (await f.Space.DescribeAsync(f.Club, f.License, default)).UsedBytes);

        // En cuanto lo guarda alguien a quien se lo cubre el club, el recorte cuenta y tiene que caber.
        var coach = await Assert.ThrowsAsync<ConflictException>(() => f.Create(f.CoachUser));
        Assert.Equal(ErrorCode.VideoClubStorageFull, coach.Code);
    }

    [Fact]
    public async Task When_the_player_leaves_the_club_his_plays_pass_to_his_account()
    {
        var f = new HighlightFixture { Stored = StorageUnits.Gb(10) };
        await f.Create(f.PelayoUser);
        f.Render(f.Clips.Items.Single(), "clubs/cd-vallobin/jugadas/golazo.mp4", sizeBytes: StorageUnits.Gb(1));
        Assert.Equal(StorageUnits.Gb(11), (await f.Space.DescribeAsync(f.Club, f.License, default)).UsedBytes);

        f.Squad.RemovePlayer(f.Pelayo.Id, f.Clock.GetUtcNow());
        await f.Release().ReleaseAsync(f.Squad, f.PelayoAccount.Id, f.Clock.GetUtcNow(), default);

        var kept = Assert.Single(await f.List(f.PelayoUser).Handle(new(), default));
        Assert.Null(kept.CoveredBy);
        Assert.Equal(StorageUnits.Gb(10), (await f.Space.DescribeAsync(f.Club, f.License, default)).UsedBytes);
        var alert = Assert.Single(f.Alerts, a => a.Kind == AlertKind.HighlightCoverEnded);
        Assert.Equal((f.PelayoAccount.Id, "/mis-jugadas"), (alert.PlayerId!.Value, alert.Link));
    }

    [Fact]
    public async Task Moving_to_another_team_of_the_club_keeps_the_cover()
    {
        var f = new HighlightFixture();
        await f.Create(f.PelayoUser);
        var filial = Team.Create("CD Vallobín B", "VAB", null);
        f.Club.AddTeam(filial.Id, f.Clock.GetUtcNow());
        var other = Squad.Create(filial.Id, f.Squad.SeasonId, f.Uploader.Id, f.Clock.GetUtcNow());
        other.LinkPlayer(other.AddPlayer("Pelayo Fernández", Position.Forward, null, null, f.Clock.GetUtcNow()).Id, f.PelayoAccount.Id);
        f.OtherSquads.Add(other);

        f.Squad.RemovePlayer(f.Pelayo.Id, f.Clock.GetUtcNow());
        await f.Release().ReleaseAsync(f.Squad, f.PelayoAccount.Id, f.Clock.GetUtcNow(), default);

        Assert.Equal(f.Club.Id, f.Highlights.Items.Single().CoveredByClubId);
        Assert.DoesNotContain(f.Alerts, a => a.Kind == AlertKind.HighlightCoverEnded);
    }
}
