using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Passes;
using Atilen.Domain.Passes;
using static Atilen.Application.Tests.Passes.MyPassesFixture;

namespace Atilen.Application.Tests.Passes;

// Lo que cada cuenta tiene por canjear.
public class PassesToRedeemTests
{
    [Fact]
    public async Task To_redeem_lists_the_passes_only_this_account_can_redeem_first_the_ones_still_valid()
    {
        var f = new MyPassesFixture();
        var me = new User(AccountType.Coach, CoachId: Guid.NewGuid());
        var soon = f.GiveTo(me, price: 0, at: Now.AddDays(-25));
        var paid = f.GiveTo(me, price: 300, at: Now.AddDays(-1));
        var expired = f.GiveTo(me, price: 0, at: Now.AddDays(-40));
        var revoked = f.GiveTo(me, price: 0, at: Now.AddDays(-3));
        revoked.Revoke(Now.AddDays(-2));
        var redeemed = f.GiveTo(me, price: 0, at: Now.AddDays(-4));
        redeemed.Redeem(me.UserId!.Value, "Yo (técnico)", Now.AddDays(-3));
        f.GiveTo(me with { UserId = Guid.NewGuid() }, price: 0, at: Now.AddDays(-1));

        var mine = await f.Handle<ListMyPassesHandler, ListMyPassesQuery, MyPassesDto>(me, new());

        Assert.Equal([soon.Id, paid.Id, revoked.Id, expired.Id], mine.ToRedeem.Select(p => p.Id));
        Assert.Equal(
            [MatchPassStatus.Pending, MatchPassStatus.Pending, MatchPassStatus.Revoked, MatchPassStatus.Expired],
            mine.ToRedeem.Select(p => p.Status));
        Assert.Equal(("CD Vallobín", "CD Vallobín", f.Played.Id), (mine.ToRedeem[0].TeamName, mine.ToRedeem[0].ClubName, mine.ToRedeem[0].Match.Id));
        Assert.True(mine.ToRedeem[0].ClubCanCharge);
        // Con precio y sin la cuenta de cobro del club activa, todavía no se puede canjear.
        Assert.False(mine.ToRedeem[1].ClubCanCharge);
        Assert.Equal([redeemed.Id], mine.Passes.Select(p => p.Id));
    }

    [Fact]
    public async Task An_approved_request_whose_pass_expired_no_longer_offers_its_code()
    {
        var f = new MyPassesFixture();
        var me = new User(AccountType.Player, PlayerId: Guid.NewGuid());
        var expired = f.GiveTo(me, price: 0, at: Now.AddDays(-40));
        var valid = f.GiveTo(me, price: 0, at: Now.AddDays(-1));
        var asked = new[] { expired, valid }.Select(pass =>
        {
            var request = MatchPassRequest.Create(f.Squad.Id, f.Team.Id, f.Played.Id, f.Club.Id, me.UserId!.Value, "Yo (jugador)", true, false, null, pass.CreatedAt);
            request.Approve(pass.Id, pass.CreatedAt);
            return request;
        }).ToList();
        f.Requests.AddRange(asked);

        var mine = await f.Handle<ListMyPassesHandler, ListMyPassesQuery, MyPassesDto>(me, new());

        Assert.Null(mine.Requests.Single(r => r.Id == asked[0].Id).PassCode);
        Assert.Equal(valid.Code, mine.Requests.Single(r => r.Id == asked[1].Id).PassCode);
    }
}
