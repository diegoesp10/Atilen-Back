using Atilen.Domain.Clubs;
using Atilen.Domain.Coaches;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Players;
using Atilen.Domain.Privacy;
using Atilen.Domain.Squads;

namespace Atilen.Domain.Tests;

public class AccountDeletionTests
{
    // ------------------------------------------------------------ la baja

    [Fact]
    public void A_deletion_is_due_thirty_days_after_it_is_requested()
    {
        var deletion = AccountDeletion.Request(Guid.NewGuid(), Guid.NewGuid(), null, null, TestData.Now);

        Assert.Equal(TestData.Now.AddDays(AccountDeletion.GraceDays), deletion.DueAt);
        Assert.True(deletion.IsPending);
        Assert.False(deletion.IsDue(deletion.DueAt.AddSeconds(-1)));
        Assert.True(deletion.IsDue(deletion.DueAt));
    }

    [Fact]
    public void A_deletion_belongs_to_exactly_one_profile()
    {
        Assert.Throws<ArgumentException>(() => AccountDeletion.Request(Guid.NewGuid(), null, null, null, TestData.Now));
        Assert.Throws<ArgumentException>(() => AccountDeletion.Request(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), null, TestData.Now));
    }

    [Fact]
    public void A_cancelled_deletion_is_no_longer_pending_and_cannot_be_cancelled_or_completed_again()
    {
        var deletion = AccountDeletion.Request(Guid.NewGuid(), null, Guid.NewGuid(), null, TestData.Now);

        deletion.Cancel(TestData.Now.AddDays(3));

        Assert.False(deletion.IsPending);
        Assert.False(deletion.IsDue(deletion.DueAt));
        var error = Assert.Throws<DomainException>(() => deletion.Cancel(TestData.Now.AddDays(4)));
        Assert.Equal(ErrorCode.PrivacyNoDeletionPending, error.Code);
        Assert.Throws<InvalidOperationException>(() => deletion.Complete(deletion.DueAt));
    }

    [Fact]
    public void A_deletion_is_completed_only_once_its_time_has_come()
    {
        var deletion = AccountDeletion.Request(Guid.NewGuid(), null, null, Guid.NewGuid(), TestData.Now);

        Assert.Throws<InvalidOperationException>(() => deletion.Complete(TestData.Now.AddDays(29)));
        deletion.Complete(deletion.DueAt);

        Assert.Equal(deletion.DueAt, deletion.CompletedAt);
        Assert.False(deletion.IsPending);
    }

    // ------------------------------------------------------------ el perfil

    [Fact]
    public void A_forgotten_player_keeps_no_personal_data()
    {
        var player = TestData.NewPlayer();
        player.SetPhoto("foto.jpg");
        player.SetPublicProfile(true);
        player.Verify(TestData.Now);

        player.Forget(TestData.Now);

        Assert.Equal((Player.DeletedName, "", null, null, false, null), (player.DisplayName, player.NormalizedName, player.BirthDate, player.PhotoKey, player.PublicProfile, player.VerifiedAt));
        Assert.True(player.IsDeleted);
    }

    [Fact]
    public void A_forgotten_coach_keeps_no_personal_data()
    {
        var coach = TestData.NewCoach();
        coach.SetPhoto("foto.jpg");
        coach.Verify(TestData.Now);

        coach.Forget(TestData.Now);

        Assert.Equal((Coach.DeletedName, "", null, null), (coach.DisplayName, coach.NormalizedName, coach.PhotoKey, coach.VerifiedAt));
        Assert.True(coach.IsDeleted);
    }

    // ------------------------------------------------------------ la plantilla

    [Fact]
    public void A_forgotten_player_stays_in_the_squad_history_as_left_and_without_account()
    {
        var (squad, _) = TestData.NewSquad();
        var playerId = Guid.NewGuid();
        var entry = squad.AddPlayer("Pelayo Fernández", Position.Forward, 9, null, TestData.Now);
        squad.LinkPlayer(entry.Id, playerId);
        var other = squad.AddPlayer("Abel Pablo", Position.Defender, 4, null, TestData.Now);

        var forgotten = squad.ForgetPlayer(playerId, TestData.Now.AddDays(1));

        Assert.Equal(entry.Id, Assert.Single(forgotten).Id);
        Assert.Equal((SquadPlayerStatus.Left, (Guid?)null, "Pelayo Fernández"), (entry.Status, entry.PlayerId, entry.FullName));
        Assert.True(other.IsActive);
        Assert.False(squad.IsMember(playerId));
    }

    [Fact]
    public void A_forgotten_coach_leaves_the_staff()
    {
        var (squad, coachId) = TestData.NewSquad();

        squad.ForgetStaff(coachId, TestData.Now.AddDays(1));

        Assert.False(squad.IsStaff(coachId, TestData.Today));
        Assert.Single(squad.Staff);
    }

    // ------------------------------------------------------------ el club cerrado

    [Fact]
    public void A_closed_squad_is_seen_by_no_one_and_reopens_as_it_was()
    {
        var (squad, coachId) = TestData.NewSquad();
        var playerId = Guid.NewGuid();
        var entry = squad.AddPlayer("Pelayo Fernández", Position.Forward, 9, null, TestData.Now);
        squad.LinkPlayer(entry.Id, playerId);
        squad.SetVisibility(SquadVisibility.Public);

        squad.Close(TestData.Now);

        Assert.True(squad.IsClosed);
        Assert.Equal(SquadVisibility.Private, squad.Visibility);
        Assert.False(squad.IsMember(playerId));
        Assert.False(squad.IsStaff(coachId, TestData.Today));
        Assert.False(squad.CanBeViewedBy(coachId, playerId, TestData.Today));

        squad.Reopen();

        Assert.False(squad.IsClosed);
        Assert.True(squad.IsMember(playerId));
        // El cuerpo técnico salió al cerrarse: el club que vuelve lo nombra de nuevo.
        Assert.False(squad.IsStaff(coachId, TestData.Today));
    }

    [Fact]
    public void A_closed_club_frees_its_teams_and_loses_its_badge_and_links()
    {
        var club = Club.Register(Guid.NewGuid(), "Club Deportivo Atilen", TestData.Now);
        club.AddTeam(TestData.HomeTeamId, TestData.Now);
        club.Verify(TestData.Now);
        club.SetSocialLinks(ClubSocialLinks.Create("https://atilen.example", null, null, null, null, null));

        club.Close(TestData.Now.AddDays(1));

        Assert.True(club.IsClosed);
        Assert.Empty(club.Teams);
        Assert.False(club.Manages(TestData.HomeTeamId));
        Assert.Null(club.VerifiedAt);
        Assert.True(club.SocialLinks.IsEmpty);
        Assert.Equal("Club Deportivo Atilen", club.Name);
    }
}
