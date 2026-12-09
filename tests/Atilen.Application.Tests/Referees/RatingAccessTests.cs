using Atilen.Application.Common;
using Atilen.Domain.Clubs;
using Atilen.Domain.Coaches;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Squads;
using static Atilen.Application.Tests.Referees.RefereeFixture;

namespace Atilen.Application.Tests.Referees;

// Quién puede poner nota y cuándo: el club y los técnicos de los dos equipos, una vez y después del partido.
public class RatingAccessTests
{
    [Fact]
    public async Task The_club_rates_each_official_once_and_the_rating_is_final()
    {
        var f = new RefereeFixture();

        var saved = await f.Rate(f.ClubUser, 7, "Bien colocada");
        var again = await Assert.ThrowsAsync<ConflictException>(() => f.Rate(f.ClubUser, 9, null));
        Assert.Equal(ErrorCode.RefereeAlreadyRated, again.Code);

        var rating = Assert.Single(f.Store.Ratings);
        Assert.Equal((7, "Bien colocada", f.Home.Id, "CD Vallobín", f.Club.Id), (rating.Score, rating.Comment, rating.TeamId, rating.RaterName, rating.RatedByClubId));
        var official = Assert.Single(saved.Officials);
        Assert.Equal((7, 7.0, 1), (official.MyScore, official.Average, official.Ratings));
        var shown = Assert.Single(official.TeamRatings);
        Assert.Equal(("CD Vallobín", "CD Vallobín", true, "Bien colocada"), (shown.TeamName, shown.RatedBy.Name, shown.RatedBy.Club, shown.Comment));
        Assert.Equal((true, f.Home.Id), (saved.CanRate, saved.RaterTeamId));
    }

    [Fact]
    public async Task A_coach_of_the_other_team_rates_too_and_both_ratings_are_public()
    {
        var f = new RefereeFixture();
        var coach = Coach.Register(Guid.NewGuid(), "Pepe Rivero", Now);
        f.Coaches.Add(coach);
        f.Squads.Add(Squad.Create(f.Away.Id, f.Match.SeasonId, coach.Id, Now.AddDays(-30), StaffRole.AssistantCoach));

        await f.Rate(f.ClubUser, 8, "Dejó jugar");
        await f.Rate(new User(CoachId: coach.Id), 4, "Se comió un penalti claro");

        var away = Assert.Single(f.Store.Ratings, r => r.TeamId == f.Away.Id);
        Assert.Equal(("Pepe Rivero", (StaffRole?)StaffRole.AssistantCoach, coach.Id), (away.RaterName, away.RaterStaffRole, away.RatedByCoachId));

        var anonymous = await f.View(new Anonymous());
        Assert.Equal((false, false, (Guid?)null), (anonymous.CanRate, anonymous.NeedsLicense, anonymous.RaterTeamId));
        var official = Assert.Single(anonymous.Officials);
        Assert.Null(official.MyScore);
        Assert.Equal(
            [(f.Home.Id, 8, "CD Vallobín", (StaffRole?)null), (f.Away.Id, 4, "Pepe Rivero", StaffRole.AssistantCoach)],
            official.TeamRatings.Select(r => (r.TeamId, r.Score, r.RatedBy.Name, r.RatedBy.StaffRole)));
        Assert.Equal(6.0, official.Average);
    }

    [Fact]
    public async Task Only_the_teams_that_played_can_rate_and_only_after_the_match()
    {
        var f = new RefereeFixture();
        var outsider = Club.Register(Guid.NewGuid(), "Otro club", Now);
        outsider.AddTeam(Guid.NewGuid(), Now);
        f.Clubs.Add(outsider);

        var foreign = await Assert.ThrowsAsync<ForbiddenException>(() => f.Rate(new User(ClubId: outsider.Id), 5, null));
        Assert.Equal(ErrorCode.RefereeTeamNotInMatch, foreign.Code);

        f.Match.UpdateFixture(f.Match.Matchday, Now.AddDays(2), null);
        var early = await Assert.ThrowsAsync<ConflictException>(() => f.Rate(f.ClubUser, 5, null));
        Assert.Equal(ErrorCode.RefereeMatchNotOver, early.Code);
        Assert.Empty(f.Store.Ratings);
    }

    [Fact]
    public async Task Players_and_visitors_see_referees_but_cannot_rate_them()
    {
        var f = new RefereeFixture();
        var error = await Assert.ThrowsAsync<ForbiddenException>(() => f.Rate(new User(PlayerId: Guid.NewGuid()), 5, null));
        Assert.Equal(ErrorCode.RefereeStaffOnly, error.Code);
        await Assert.ThrowsAsync<UnauthenticatedException>(() => f.Rate(new Anonymous(), 5, null));

        var seen = await f.View(new User(PlayerId: Guid.NewGuid()));
        Assert.Equal((false, "Sara Ovies García"), (seen.CanRate, Assert.Single(seen.Officials).Name));
    }
}
