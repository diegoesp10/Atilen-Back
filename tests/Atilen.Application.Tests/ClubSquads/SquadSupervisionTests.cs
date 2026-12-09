using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Common;
using Atilen.Application.Passes;
using Atilen.Application.Videos;
using Atilen.Domain.Clubs;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Players;
using Atilen.Domain.Videos;
using static Atilen.Application.Tests.ClubSquads.ClubSquadFixture;

namespace Atilen.Application.Tests.ClubSquads;

// Supervisar la plantilla: el club la ve entera, la huella de la página y el visor del administrador.
public class SquadSupervisionTests
{
    [Fact]
    public async Task The_club_supervises_the_squad_of_its_team_and_only_the_staff_manages_it()
    {
        var f = new ClubSquadFixture();

        var club = await f.GetSquad(f.ClubUser).Handle(new(f.Squad.Id), default);
        var staff = await f.GetSquad(f.CoachUser).Handle(new(f.Squad.Id), default);

        Assert.Equal((false, true, false), (club.CanManage, club.CanSupervise, club.CanInvitePlayers));
        Assert.Equal((true, true, true), (staff.CanManage, staff.CanSupervise, staff.CanInvitePlayers));
        Assert.Equal(["Pelayo Fernández"], club.Players.Select(p => p.FullName));
        Assert.Equal([f.Coach.Id], club.Staff.Select(s => s.CoachId));
    }

    // La página de la plantilla se pone al día sola: la huella cambia con lo que se cambia en las fichas (posición, baja,
    // reincorporación) y el detalle trae la misma, para el cuerpo técnico, el club y el administrador; nadie más la ve.
    [Fact]
    public async Task The_squad_stamp_follows_the_roster_and_matches_the_detail()
    {
        var f = new ClubSquadFixture();
        var pelayo = f.Squad.ActivePlayers.Single();
        async Task<string> Stamp(ICurrentUser user) => (await f.GetSquadStamp(user).Handle(new(f.Squad.Id), default)).Stamp;

        var before = await Stamp(f.CoachUser);
        Assert.Equal(before, (await f.GetSquad(f.CoachUser).Handle(new(f.Squad.Id), default)).Stamp);
        Assert.Equal(before, await Stamp(f.ClubUser));
        Assert.Equal(before, await Stamp(new Admin(Guid.NewGuid())));
        Assert.Equal(before, await Stamp(f.CoachUser));

        f.Squad.UpdatePlayer(pelayo.Id, pelayo.FullName, Position.Midfielder, pelayo.ShirtNumber);
        var moved = await Stamp(f.CoachUser);
        Assert.NotEqual(before, moved);
        Assert.Equal(moved, (await f.GetSquad(f.ClubUser).Handle(new(f.Squad.Id), default)).Stamp);

        f.Squad.RemovePlayer(pelayo.Id, Now);
        var left = await Stamp(f.CoachUser);
        Assert.NotEqual(moved, left);

        f.Squad.ReinstatePlayer(pelayo.Id);
        Assert.NotEqual(left, await Stamp(f.CoachUser));

        var stranger = Club.Register(Guid.NewGuid(), "Otro club", Now);
        f.OtherClubs.Add(stranger);
        await Assert.ThrowsAsync<ForbiddenException>(() => Stamp(new User(ClubId: stranger.Id, UserId: stranger.UserId)));
    }

    // Visor del administrador: ve por dentro cualquier plantilla y sus vídeos, pero no gestiona ni registra nada.
    [Fact]
    public async Task The_admin_sees_any_squad_from_inside_but_cannot_record_anything()
    {
        var f = new ClubSquadFixture();
        var admin = new Admin(Guid.NewGuid());
        var noClubs = Stub<IClubStore>((method, _) => throw new NotSupportedException(method));

        Assert.True(SquadAccess.CanView(f.Squad, admin, TimeProvider.System));
        Assert.True(await SquadAccess.IsInsiderAsync(f.Squad, admin, TimeProvider.System, noClubs, default));
        Assert.False(await SquadAccess.IsManagerAsync(f.Squad, admin, TimeProvider.System, noClubs, default));

        var video = MatchVideo.Upload(f.Squad.Id, f.Team.Id, f.Played.Id, f.Squad.SeasonId, null, VideoPart.Full, "Partido", "partido.mp4", "video/mp4",
            50_000_000, "clave", Now, f.Club.Id);
        var level = VideoAccess.LevelFor(video, f.Squad, admin, MatchInsight.None, TimeProvider.System);
        Assert.Equal(VideoAccessLevel.Admin, level);
        Assert.True(VideoAccess.CanWatch(level));
        Assert.False(VideoAccess.CanDownload(level, manager: false, MatchInsight.None));

        var error = await Assert.ThrowsAsync<ForbiddenException>(() =>
            f.Record(admin).Handle(new(f.Squad.Id, f.Played.Id, [Line(f.Squad.ActivePlayers.Single().Id)]), default));
        Assert.Equal(ErrorCode.SquadStaffOnly, error.Code);
        Assert.Empty(f.Performances);
    }
}
