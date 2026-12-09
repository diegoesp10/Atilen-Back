using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Attendance;
using Atilen.Application.Common;
using Atilen.Domain.Common.Errors;

namespace Atilen.Application.Tests.Attendance;

// Quién usa la taquilla: solo la cuenta de club y con la licencia del club.
public class AttendanceAccessTests
{
    [Fact]
    public async Task Only_a_club_account_uses_the_ticket_office()
    {
        var f = new AttendanceFixture();
        await f.Record(f.ClubUser).Handle(new(f.Played.Id, 110, [new(null, "General", 500, 120)], null, null), default);
        ICurrentUser[] others =
        [
            new AttendanceUser(Guid.NewGuid(), CoachId: Guid.NewGuid(), Type: AccountType.Coach),
            new AttendanceUser(Guid.NewGuid(), PlayerId: Guid.NewGuid(), Type: AccountType.Player),
            new AttendanceUser(Guid.NewGuid(), Admin: true),
        ];

        foreach (var user in others)
        {
            var errors = new[]
            {
                await Assert.ThrowsAsync<ForbiddenException>(() => f.Record(user).Handle(new(f.Played.Id, 1, [], null, null), default)),
                await Assert.ThrowsAsync<ForbiddenException>(() => f.Delete(user).Handle(new(f.Played.Id), default)),
                await Assert.ThrowsAsync<ForbiddenException>(() => f.Get(user).Handle(new(null), default)),
                await Assert.ThrowsAsync<ForbiddenException>(() => f.Export(user).Handle(new(null), default)),
                await Assert.ThrowsAsync<ForbiddenException>(() => f.BoxOffice(user).Handle(new(new BoxOfficeKey.OfClub(f.Today.Id), null), default)),
                await Assert.ThrowsAsync<ForbiddenException>(() => f.Open(user).Handle(new(new BoxOfficeKey.OfClub(f.Today.Id), null, null), default)),
                await Assert.ThrowsAsync<ForbiddenException>(() => f.CreateLink(user).Handle(new(f.Today.Id), default)),
            };
            Assert.All(errors, e => Assert.Equal(ErrorCode.AuthClubAccountRequired, e.Code));
        }

        Assert.Equal(230, f.Attendances.Items.Single().Tickets.Sum(t => t.Sold) + f.Attendances.Items.Single().FreeEntries);
        Assert.Equal(1, f.Saves);
    }

    [Fact]
    public async Task Without_the_club_licence_it_cannot_be_seen_recorded_deleted_or_exported_but_what_was_recorded_is_kept()
    {
        var f = new AttendanceFixture();
        await f.Record(f.ClubUser).Handle(new(f.Played.Id, 110, [new(null, "General", 500, 120)], null, null), default);
        f.Licensed = false;

        var errors = new[]
        {
            await Assert.ThrowsAsync<ForbiddenException>(() => f.Get(f.ClubUser).Handle(new(null), default)),
            await Assert.ThrowsAsync<ForbiddenException>(() => f.Record(f.ClubUser).Handle(new(f.Played.Id, 1, [], null, null), default)),
            await Assert.ThrowsAsync<ForbiddenException>(() => f.Delete(f.ClubUser).Handle(new(f.Played.Id), default)),
            await Assert.ThrowsAsync<ForbiddenException>(() => f.Export(f.ClubUser).Handle(new(null), default)),
            await Assert.ThrowsAsync<ForbiddenException>(() => f.Open(f.ClubUser).Handle(new(new BoxOfficeKey.OfClub(f.Today.Id), null, null), default)),
        };

        Assert.All(errors, e => Assert.Equal(ErrorCode.AttendanceLicenseRequired, e.Code));
        Assert.Equal(110, Assert.Single(f.Attendances.Items).FreeEntries);
        Assert.Equal(1, f.Saves);

        // Al renovarla vuelve a estar todo.
        f.Licensed = true;
        Assert.True((await f.Get(f.ClubUser).Handle(new(null), default)).Matches.Single(m => m.MatchId == f.Played.Id).Recorded);
    }
}
