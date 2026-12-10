using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Passes;
using Atilen.Domain.Alerts;
using Atilen.Domain.Audit;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Passes;

namespace Atilen.Application.Tests.Passes;

// Mandar el pase a una cuenta: el aviso, quién lo canjea y quién puede revocarlo.
public class SentPassTests
{
    [Fact]
    public async Task A_pass_sent_to_an_account_waits_in_its_to_redeem_with_an_alert_and_says_for_whom_it_is()
    {
        var f = new MyPassesFixture();

        var sent = await f.Send(f.CoachUser, PassRecipientKind.Club, f.RivalClub.Id);

        var pass = f.Added.Single(p => p.Id == sent.Id);
        Assert.Equal(f.RivalClub.UserId, pass.ForUserId);
        Assert.Null(pass.RequestId);
        Assert.Equal("Real Titánico", sent.ForAccount);
        Assert.False(sent.FromRequest);

        var alert = Assert.Single(f.Alerts);
        Assert.Equal((AlertKind.PassReceived, f.RivalClub.Id, "/mis-pases?tab=por-canjear"), (alert.Kind, alert.ClubId!.Value, alert.Link));
        Assert.StartsWith("Iván Prieto (CD Vallobín) te manda un pase para ver el acta interna del CD Vallobín - Real Titánico.", alert.Message);

        var mine = await f.Handle<ListMyPassesHandler, ListMyPassesQuery, MyPassesDto>(f.RivalClubUser, new());
        var waiting = Assert.Single(mine.ToRedeem);
        Assert.Equal((sent.Id, false, "Iván Prieto", MatchPassStatus.Pending), (waiting.Id, waiting.FromRequest, waiting.SentByCoach, waiting.Status));

        var given = await f.Handle<ListGivenPassesHandler, ListGivenPassesQuery, GivenPassesDto>(f.CoachUser, new());
        Assert.Equal("Real Titánico", given.Passes.Single(p => p.Pass.Id == sent.Id).Pass.ForAccount);
    }

    [Fact]
    public async Task The_redeem_page_tells_only_the_account_it_was_sent_to_which_coach_sent_it()
    {
        var f = new MyPassesFixture();
        var byCoach = await f.Send(f.CoachUser, PassRecipientKind.Club, f.RivalClub.Id);
        var byClub = await f.Send(f.ClubUser, PassRecipientKind.Coach, f.Scout.Id);
        var scoutUser = new User(AccountType.Coach, CoachId: f.Scout.Id) { UserId = f.Scout.UserId };

        var forRival = await f.Preview(f.RivalClubUser, byCoach.Code);
        Assert.Equal(("Iván Prieto", "CD Vallobín", false), (forRival.SentByCoach, forRival.ClubName, forRival.ForSomeoneElse));

        var forAnother = await f.Preview(f.ClubUser, byCoach.Code);
        Assert.Null(forAnother.SentByCoach);
        Assert.True(forAnother.ForSomeoneElse);

        Assert.Null((await f.Preview(scoutUser, byClub.Code)).SentByCoach);
        Assert.Null((await f.Preview(f.RivalClubUser, f.ByCoachPending.Code)).SentByCoach);
    }

    [Fact]
    public async Task Only_the_account_it_was_sent_to_redeems_it_and_redeeming_closes_its_alert()
    {
        var f = new MyPassesFixture();
        var lucia = f.AddSquadB();
        var luciaUser = new User(AccountType.Player, PlayerId: lucia.Id) { UserId = lucia.UserId };

        var sent = await f.Send(f.ClubUser, PassRecipientKind.Player, lucia.Id);
        Assert.Equal("Lucía Prado (jugador)", sent.ForAccount);
        Assert.StartsWith("CD Vallobín te manda un pase", Assert.Single(f.Alerts).Message);

        var someoneElse = await Assert.ThrowsAsync<DomainException>(() => f.Redeem(f.RivalClubUser, sent.Code));
        Assert.Equal(ErrorCode.PassNotForYou, someoneElse.Code);
        Assert.False(f.Alerts[0].IsResolved);

        var redeemed = await f.Redeem(luciaUser, sent.Code);

        Assert.Equal(sent.Id, redeemed.Id);
        Assert.Equal("Lucía Prado (jugador)", f.Added.Single(p => p.Id == sent.Id).RedeemedByName);
        Assert.True(f.Alerts[0].IsResolved);
    }

    [Fact]
    public async Task Revoking_a_sent_pass_closes_its_alert()
    {
        var f = new MyPassesFixture();
        var sent = await f.Send(f.CoachUser, PassRecipientKind.Coach, f.Scout.Id);

        var passes = await f.Revoke(f.CoachUser, sent.Id);

        Assert.Equal(MatchPassStatus.Revoked, passes.Passes.Single(p => p.Id == sent.Id).Status);
        Assert.True(Assert.Single(f.Alerts).IsResolved);
        // Dar el pase y retirarlo quedan en el registro de actividad del club, con el partido y para quién era.
        Assert.Equal([AuditAction.PassGiven, AuditAction.PassRevoked], f.Audit.Entries.Select(e => e.Action));
        Assert.All(f.Audit.Entries, e => Assert.Equal((Guid?)f.Club.Id, e.ClubId));
        Assert.Contains($"para {f.Scout.DisplayName}", f.Audit.Entries[1].Summary);
        Assert.Contains("CD Vallobín - Real Titánico", f.Audit.Entries[1].Summary);
    }

    [Fact]
    public async Task A_redeemed_pass_paid_or_free_cannot_be_revoked_by_the_club_nor_by_its_coach_but_a_pending_one_can()
    {
        var f = new MyPassesFixture();

        foreach (var user in new[] { f.ClubUser, f.CoachUser })
            foreach (var redeemed in new[] { f.ByClubPaid, f.ByCoachRedeemed })
                Assert.Equal(ErrorCode.PassRedeemedCannotRevoke, (await Assert.ThrowsAsync<DomainException>(() => f.Revoke(user, redeemed.Id))).Code);
        Assert.False(f.ByClubPaid.IsRevoked);
        Assert.False(f.ByCoachRedeemed.IsRevoked);
        Assert.True(f.ByCoachRedeemed.Grants(f.Analyst.UserId));

        var passes = await f.Revoke(f.CoachUser, f.ByCoachPending.Id);

        Assert.Equal(MatchPassStatus.Revoked, passes.Passes.Single(p => p.Id == f.ByCoachPending.Id).Status);
        Assert.False(passes.Passes.Single(p => p.Id == f.ByCoachPending.Id).CanRevoke);
        Assert.False(passes.Passes.Single(p => p.Id == f.ByClubPaid.Id).CanRevoke);
        Assert.False(passes.Passes.Single(p => p.Id == f.ByCoachRedeemed.Id).CanRevoke);
    }
}
