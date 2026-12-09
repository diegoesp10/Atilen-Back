using Atilen.Application.Common;
using Atilen.Application.Moderation;
using Atilen.Application.Referees;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Referees;
using Atilen.Domain.Squads;
using static Atilen.Application.Tests.Referees.RefereeFixture;

namespace Atilen.Application.Tests.Referees;

// Las notas de los equipos a los árbitros: la escala, el «no voto» y la confirmación.
public class RefereeRatingTests
{
    [Fact]
    public void A_rating_goes_from_0_to_10_and_is_given_by_the_club_or_a_coach()
    {
        var official = MatchOfficial.Assign(Guid.NewGuid(), Guid.NewGuid(), OfficialRole.Referee, "asturfutbol", Now);
        var club = new RefereeRater(Guid.NewGuid(), null, Guid.NewGuid(), "CD Vallobín");

        var rating = RefereeRating.Rate(official, Guid.NewGuid(), 8, "  Buen criterio  ", club, Now);
        Assert.Equal((8, "Buen criterio", "CD Vallobín", (StaffRole?)null), (rating.Score, rating.Comment, rating.RaterName, rating.RaterStaffRole));

        Assert.Equal(ErrorCode.RefereeScoreRange, Assert.Throws<DomainException>(() => RefereeRating.Rate(official, Guid.NewGuid(), 11, null, club, Now)).Code);
        Assert.Equal(ErrorCode.RefereeRaterRequired,
            Assert.Throws<DomainException>(() => RefereeRating.Rate(official, Guid.NewGuid(), 5, null, new RefereeRater(null, null, null, "Nadie"), Now)).Code);
    }

    [Fact]
    public void Not_voting_keeps_who_decided_it_but_has_no_score_nor_comment()
    {
        var official = MatchOfficial.Assign(Guid.NewGuid(), Guid.NewGuid(), OfficialRole.Referee, "asturfutbol", Now);
        var club = new RefereeRater(Guid.NewGuid(), null, Guid.NewGuid(), "CD Vallobín");

        var noVote = RefereeRating.Rate(official, Guid.NewGuid(), null, null, club, Now);
        Assert.Equal((true, (int?)null, "CD Vallobín"), (noVote.NoVote, noVote.Score, noVote.RaterName));
        Assert.Equal(ErrorCode.RefereeNoVoteComment,
            Assert.Throws<DomainException>(() => RefereeRating.Rate(official, Guid.NewGuid(), null, "Ni bien ni mal", club, Now)).Code);
    }

    [Fact]
    public async Task Not_voting_the_whole_crew_answers_each_one_once_and_leaves_the_averages_alone()
    {
        var f = new RefereeFixture();
        var assistant = Referee.Create("Pérez Díaz, Luis", null, Now);
        f.Store.Referees.Add(assistant);
        f.Store.Officials.Add(MatchOfficial.Assign(f.Match.Id, assistant.Id, OfficialRole.AssistantReferee1, "asturfutbol", Now));

        // La árbitra ya tenía nota; quedaba el asistente, que pasa a «No votado» en nombre del club.
        await f.Rate(f.ClubUser, 7, null);
        var after = await f.NoVote(f.ClubUser);

        var noVote = Assert.Single(f.Store.Ratings, r => r.RefereeId == assistant.Id);
        Assert.Equal((true, f.Club.Id, "CD Vallobín"), (noVote.NoVote, noVote.RatedByClubId, noVote.RaterName));
        var line = Assert.Single(after.Officials, o => o.RefereeId == assistant.Id);
        Assert.Equal((true, (int?)null, (double?)null, 0), (line.MyNoVote, line.MyScore, line.Average, line.Ratings));
        Assert.Equal((true, (int?)null), (Assert.Single(line.TeamRatings).NoVote, line.TeamRatings[0].Score));
        Assert.Equal((7, 7.0), (after.Officials.Single(o => o.RefereeId != assistant.Id).MyScore!.Value, after.Officials.Single(o => o.RefereeId != assistant.Id).Average!.Value));

        // Definitivo: ni otra vez «No votado» ni una nota después.
        Assert.Equal(ErrorCode.RefereeNothingToVote, (await Assert.ThrowsAsync<ConflictException>(() => f.NoVote(f.ClubUser))).Code);
        Assert.Equal(ErrorCode.RefereeAlreadyRated, (await Assert.ThrowsAsync<ConflictException>(() => f.Rate(f.ClubUser, 5, null, assistant.Id))).Code);
    }

    [Fact]
    public async Task A_no_vote_goes_without_score_or_comment()
    {
        var validator = new RateRefereeValidator(new CommentModeration(new InMemoryForbiddenWordStore()));
        Assert.True((await validator.ValidateAsync(new RateRefereeCommand(Guid.NewGuid(), Guid.NewGuid(), null, null, Confirmed: true, NoVote: true))).IsValid);
        Assert.False((await validator.ValidateAsync(new RateRefereeCommand(Guid.NewGuid(), Guid.NewGuid(), 6, null, Confirmed: true, NoVote: true))).IsValid);
        var withComment = await validator.ValidateAsync(new RateRefereeCommand(Guid.NewGuid(), Guid.NewGuid(), null, "Mal", Confirmed: true, NoVote: true));
        Assert.Contains(withComment.Errors, e => e.ErrorCode == ErrorCode.RefereeNoVoteComment);
        Assert.False((await validator.ValidateAsync(new RateRefereeCommand(Guid.NewGuid(), Guid.NewGuid(), null, null, Confirmed: true))).IsValid);
    }

    [Fact]
    public async Task The_rating_has_to_be_confirmed()
    {
        var validator = new RateRefereeValidator(new CommentModeration(new InMemoryForbiddenWordStore()));
        var unconfirmed = await validator.ValidateAsync(new RateRefereeCommand(Guid.NewGuid(), Guid.NewGuid(), 7, null));
        Assert.Contains(unconfirmed.Errors, e => e.ErrorCode == ErrorCode.RefereeRatingNotConfirmed);
        Assert.True((await validator.ValidateAsync(new RateRefereeCommand(Guid.NewGuid(), Guid.NewGuid(), 7, null, Confirmed: true))).IsValid);
    }
}
