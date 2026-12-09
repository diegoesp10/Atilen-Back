using Atilen.Application.Common;
using Atilen.Application.Moderation;
using Atilen.Application.Referees;
using Atilen.Domain.Coaches;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Highlights;
using Atilen.Domain.Referees;
using Atilen.Domain.Squads;
using static Atilen.Application.Tests.Referees.RefereeFixture;

namespace Atilen.Application.Tests.Referees;

// Las jugadas adjuntas a una nota: cuántas, sus comentarios, quién las ve y cómo se añaden después.
public class RatingClipRulesTests
{
    [Fact]
    public void Clips_go_with_a_score_five_at_most_and_never_twice()
    {
        var official = MatchOfficial.Assign(Guid.NewGuid(), Guid.NewGuid(), OfficialRole.Referee, "asturfutbol", Now);
        var rater = new RefereeRater(Guid.NewGuid(), null, Guid.NewGuid(), "CD Vallobín");
        static RefereeClipData Clip(Guid? clipId = null, int? minute = 34) =>
            new(clipId ?? Guid.NewGuid(), RefereeCallVerdict.Wrong, RefereeCallKind.Penalty, minute, "  Agarrón dentro del área  ");
        RefereeRating Rate(int? score, params RefereeClipData[] clips) => RefereeRating.Rate(official, Guid.NewGuid(), score, null, rater, Now, clips);

        var rating = Rate(4, Clip(), Clip(minute: null));
        Assert.Equal([(0, "Agarrón dentro del área", (int?)34), (1, "Agarrón dentro del área", null)], rating.Clips.Select(c => (c.Position, c.Note, c.Minute)));

        Assert.Equal(ErrorCode.RefereeNoVoteClips, Assert.Throws<DomainException>(() => Rate(null, Clip())).Code);
        Assert.Equal(ErrorCode.RefereeTooManyClips, Assert.Throws<DomainException>(() => Rate(4, [.. Enumerable.Range(0, 6).Select(_ => Clip())])).Code);
        var same = Guid.NewGuid();
        Assert.Equal(ErrorCode.RefereeClipRepeated, Assert.Throws<DomainException>(() => Rate(4, Clip(same), Clip(same))).Code);
        Assert.Equal(ErrorCode.RefereeClipMinuteRange, Assert.Throws<DomainException>(() => Rate(4, Clip(minute: 151))).Code);
    }

    [Fact]
    public async Task Clip_notes_follow_the_comment_rules_and_a_no_vote_goes_without_clips()
    {
        var validator = new RateRefereeValidator(new CommentModeration(new InMemoryForbiddenWordStore()));
        var clip = new RefereeClipRequest(Guid.NewGuid(), 100, 112, RefereeCallVerdict.Wrong, RefereeCallKind.Offside, 12, "Fuera de juego de un metro");
        RateRefereeCommand Rating(params RefereeClipRequest[] clips) => new(Guid.NewGuid(), Guid.NewGuid(), 5, null, Confirmed: true, Clips: clips);

        Assert.True((await validator.ValidateAsync(Rating(clip))).IsValid);

        var insult = Assert.Single((await validator.ValidateAsync(Rating(clip, clip with { Note = "Un payaso con silbato" }))).Errors);
        Assert.Equal((ErrorCode.RefereeCommentNotAllowed, "Clips[1].Note"), (insult.ErrorCode, insult.PropertyName));
        Assert.Contains((await validator.ValidateAsync(Rating(clip with { Minute = 200 }))).Errors, e => e.ErrorCode == ErrorCode.RefereeClipMinuteRange);
        Assert.Contains((await validator.ValidateAsync(Rating([.. Enumerable.Repeat(clip, 6)]))).Errors, e => e.ErrorCode == ErrorCode.RefereeTooManyClips);

        var noVote = await validator.ValidateAsync(new RateRefereeCommand(Guid.NewGuid(), Guid.NewGuid(), null, null, Confirmed: true, NoVote: true, Clips: [clip]));
        Assert.Contains(noVote.Errors, e => e.ErrorCode == ErrorCode.RefereeNoVoteClips);
    }

    [Fact]
    public async Task Clips_are_public_with_the_rating_until_the_administration_withdraws_one()
    {
        var f = new RefereeFixture();
        var file = f.ReadyClip(100, 112);
        var official = f.Store.Officials[0];
        var rating = RefereeRating.Rate(official, f.Home.Id, 3, "Se comió un penalti", new RefereeRater(f.Club.Id, null, Guid.NewGuid(), "CD Vallobín"), Now,
            [new(file.Id, RefereeCallVerdict.Wrong, RefereeCallKind.Penalty, 67, "Agarrón dentro del área"),
             // Un recorte que ya no está (no debería pasar: la base no lo deja borrar): se enseña como no preparado.
             new(Guid.NewGuid(), RefereeCallVerdict.Right, RefereeCallKind.Offside, 80, null)]);
        f.Store.Ratings.Add(rating);

        var clips = Assert.Single(Assert.Single((await f.View(new Anonymous())).Officials).TeamRatings).Clips;
        Assert.Equal(
            [(RefereeCallVerdict.Wrong, RefereeCallKind.Penalty, (int?)67, "Agarrón dentro del área", HighlightClipStatus.Ready, true, false),
             (RefereeCallVerdict.Right, RefereeCallKind.Offside, 80, null, HighlightClipStatus.Failed, false, false)],
            clips.Select(c => (c.Verdict, c.Call, c.Minute, c.Note, c.Status, c.HasPoster, c.Hidden)));

        rating.HideClip(clips[0].Id, Guid.NewGuid(), Now);
        var hidden = Assert.Single(Assert.Single((await f.View(new Anonymous())).Officials).TeamRatings).Clips[0];
        Assert.Equal(((string?)null, false, true), (hidden.Note, hidden.HasPoster, hidden.Hidden));
        rating.ShowClip(clips[0].Id);
        Assert.False(rating.Clips.First().Hidden);
        Assert.Equal(ErrorCode.RefereeClipNotFound, Assert.Throws<DomainException>(() => rating.HideClip(Guid.NewGuid(), null, Now)).Code);
    }

    [Fact]
    public void Clips_are_added_later_to_a_score_up_to_five_and_never_twice()
    {
        var official = MatchOfficial.Assign(Guid.NewGuid(), Guid.NewGuid(), OfficialRole.Referee, "asturfutbol", Now);
        var clubId = Guid.NewGuid();
        var coachId = Guid.NewGuid();
        static RefereeClipData Clip(Guid? clipId = null) => new(clipId ?? Guid.NewGuid(), RefereeCallVerdict.Right, RefereeCallKind.Offside, 70, null);

        var first = Clip();
        var rating = RefereeRating.Rate(official, Guid.NewGuid(), 6, null, new RefereeRater(clubId, null, Guid.NewGuid(), "CD Vallobín"), Now, [first, Clip()]);
        Assert.Equal(3, rating.ClipsLeft);

        rating.AttachClips([Clip(), Clip(), Clip()], Now.AddDays(3));
        Assert.Equal([0, 1, 2, 3, 4], rating.Clips.Select(c => c.Position));
        Assert.Equal((0, (int?)6, Now, Now.AddDays(3)), (rating.ClipsLeft, rating.Score, rating.CreatedAt, rating.UpdatedAt));
        Assert.Equal(ErrorCode.RefereeClipsNoRoom, Assert.Throws<DomainException>(() => rating.AttachClips([Clip()], Now)).Code);

        var two = RefereeRating.Rate(official, Guid.NewGuid(), 6, null, new RefereeRater(clubId, null, null, "CD Vallobín"), Now, [first]);
        Assert.Equal(ErrorCode.RefereeClipRepeated, Assert.Throws<DomainException>(() => two.AttachClips([Clip(first.ClipId)], Now)).Code);

        var noVote = RefereeRating.Rate(official, Guid.NewGuid(), null, null, new RefereeRater(clubId, null, null, "CD Vallobín"), Now);
        Assert.Equal(0, noVote.ClipsLeft);
        Assert.Equal(ErrorCode.RefereeNoVoteClips, Assert.Throws<DomainException>(() => noVote.AttachClips([Clip()], Now)).Code);

        // Solo quien la firmó: el club que la puso o el mismo técnico.
        var byCoach = RefereeRating.Rate(official, Guid.NewGuid(), 6, null, new RefereeRater(null, coachId, null, "Pepe Rivero"), Now);
        Assert.Equal([true, false, true, false, false], new[]
        {
            rating.IsBy(clubId, null), rating.IsBy(Guid.NewGuid(), null), byCoach.IsBy(null, coachId), byCoach.IsBy(clubId, null), byCoach.IsBy(null, Guid.NewGuid()),
        });
    }

    [Fact]
    public async Task Whoever_rated_adds_clips_to_the_saved_rating_once_the_video_is_up()
    {
        var f = new RefereeFixture();
        var coach = Coach.Register(Guid.NewGuid(), "Pepe Rivero", Now);
        f.Coaches.Add(coach);
        f.Squads.Add(Squad.Create(f.Home.Id, f.Match.SeasonId, coach.Id, Now.AddDays(-30), StaffRole.HeadCoach));
        var file = f.ReadyClip(100, 112);
        var request = new RefereeClipRequest(file.VideoId, 100, 112, RefereeCallVerdict.Wrong, RefereeCallKind.Penalty, 67, "Agarrón dentro del área");

        // Sin nota todavía no hay a qué adjuntarlas.
        Assert.Equal(ErrorCode.RefereeClipsNeedRating, (await Assert.ThrowsAsync<ConflictException>(() => f.AttachClips(f.ClubUser, request))).Code);

        await f.Rate(new User(CoachId: coach.Id), 6, null);
        Assert.Equal(RefereeRating.MaxClips, Assert.Single((await f.View(new User(CoachId: coach.Id))).Officials).MyClipsLeft);
        // El club no la puso: no puede añadirle nada, porque salen a nombre del técnico.
        Assert.Equal(0, Assert.Single((await f.View(f.ClubUser)).Officials).MyClipsLeft);
        Assert.Equal(0, Assert.Single((await f.View(new Anonymous())).Officials).MyClipsLeft);
        Assert.Equal(ErrorCode.RefereeClipsAuthorOnly, (await Assert.ThrowsAsync<ForbiddenException>(() => f.AttachClips(f.ClubUser, request))).Code);

        var after = Assert.Single((await f.AttachClips(new User(CoachId: coach.Id), request)).Officials);
        var saved = Assert.Single(after.TeamRatings);
        Assert.Equal((6, "Pepe Rivero", RefereeRating.MaxClips - 1), (saved.Score, saved.RatedBy.Name, after.MyClipsLeft));
        var clip = Assert.Single(saved.Clips);
        Assert.Equal((RefereeCallVerdict.Wrong, RefereeCallKind.Penalty, (int?)67, HighlightClipStatus.Ready), (clip.Verdict, clip.Call, clip.Minute, clip.Status));
        Assert.Equal(file.Id, Assert.Single(Assert.Single(f.Store.Ratings).Clips).ClipId);

        // El mismo tramo otra vez no vale, y entre todas caben 5.
        Assert.Equal(ErrorCode.RefereeClipRepeated, (await Assert.ThrowsAsync<DomainException>(() => f.AttachClips(new User(CoachId: coach.Id), request))).Code);
        var tooMany = Enumerable.Range(0, RefereeRating.MaxClips).Select(i => request with { StartSeconds = 200 + i * 20, EndSeconds = 210 + i * 20 }).ToArray();
        Assert.Equal(ErrorCode.RefereeClipsNoRoom, (await Assert.ThrowsAsync<ConflictException>(() => f.AttachClips(new User(CoachId: coach.Id), tooMany))).Code);
    }

    [Fact]
    public async Task Adding_clips_needs_at_least_one_confirmed_and_follows_the_clip_rules()
    {
        var validator = new AttachRefereeClipsValidator(new CommentModeration(new InMemoryForbiddenWordStore()));
        var clip = new RefereeClipRequest(Guid.NewGuid(), 100, 112, RefereeCallVerdict.Right, RefereeCallKind.Goal, 12, null);

        Assert.True((await validator.ValidateAsync(new AttachRefereeClipsCommand(Guid.NewGuid(), Guid.NewGuid(), [clip], Confirmed: true))).IsValid);
        Assert.False((await validator.ValidateAsync(new AttachRefereeClipsCommand(Guid.NewGuid(), Guid.NewGuid(), [], Confirmed: true))).IsValid);
        Assert.Contains((await validator.ValidateAsync(new AttachRefereeClipsCommand(Guid.NewGuid(), Guid.NewGuid(), [clip]))).Errors,
            e => e.ErrorCode == ErrorCode.RefereeRatingNotConfirmed);
        Assert.Contains((await validator.ValidateAsync(new AttachRefereeClipsCommand(Guid.NewGuid(), Guid.NewGuid(), [clip with { Note = "Un payaso con silbato" }], Confirmed: true))).Errors,
            e => e.ErrorCode == ErrorCode.RefereeCommentNotAllowed);
    }
}
