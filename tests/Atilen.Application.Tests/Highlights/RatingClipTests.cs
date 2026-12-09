using Atilen.Application.Common;
using Atilen.Domain.Alerts;
using Atilen.Domain.Clubs;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Highlights;
using Atilen.Domain.Licensing;
using Atilen.Domain.Referees;

namespace Atilen.Application.Tests.Highlights;

// Jugadas adjuntas a las notas a los árbitros: el mismo recorte que las jugadas destacadas.
public class RatingClipTests
{
    [Fact]
    public async Task A_rating_with_clips_cuts_them_from_the_team_video_and_shows_them_while_they_are_prepared()
    {
        var f = new HighlightFixture();
        var rating = await f.RateWithClips(f.ClubUser, f.Clip(754.34m, 769m, RefereeCallVerdict.Wrong, RefereeCallKind.Penalty, 67, "Agarrón dentro del área"));

        var clip = Assert.Single(f.Clips.Items);
        Assert.Equal((f.Video.Id, 754.3m, 769m, HighlightClipStatus.Pending), (clip.VideoId, clip.StartSeconds, clip.EndSeconds, clip.Status));
        var saved = Assert.Single(Assert.Single(f.Referees.Ratings).Clips);
        Assert.Equal((clip.Id, RefereeCallVerdict.Wrong, RefereeCallKind.Penalty, 67, "Agarrón dentro del área"), (saved.ClipId, saved.Verdict, saved.Call, saved.Minute, saved.Note));
        var shown = Assert.Single(Assert.Single(Assert.Single(rating.Officials).TeamRatings).Clips);
        Assert.Equal((saved.Id, HighlightClipStatus.Pending, false, false), (shown.Id, shown.Status, shown.HasPoster, shown.Hidden));
    }

    [Fact]
    public async Task A_rating_clip_reuses_a_stretch_already_cut_and_takes_no_more_space()
    {
        var f = new HighlightFixture { Stored = StorageUnits.Gb(10) };
        await f.Create(f.CoachUser);
        f.Render(f.Clips.Items.Single(), "clubs/cd-vallobin/jugadas/golazo.mp4", sizeBytes: StorageUnits.Gb(1));

        await f.RateWithClips(f.ClubUser, f.Clip(754.34m, 769m));

        var clip = Assert.Single(f.Clips.Items);
        Assert.Equal(clip.Id, Assert.Single(Assert.Single(f.Referees.Ratings).Clips).ClipId);
        Assert.Equal(StorageUnits.Gb(11), (await f.Space.DescribeAsync(f.Club, f.License, default)).UsedBytes);
    }

    [Fact]
    public async Task Rating_clips_come_only_from_the_video_of_that_match_uploaded_by_the_team()
    {
        var f = new HighlightFixture();
        var rival = Club.Register(Guid.NewGuid(), "Real Titánico", f.Clock.GetUtcNow());
        rival.AddTeam(f.Rival.Id, f.Clock.GetUtcNow());
        f.OtherClubs.Add(rival);

        var foreign = await Assert.ThrowsAsync<ForbiddenException>(() => f.RateWithClips(new User(rival.UserId, ClubId: rival.Id), f.Clip(100, 110)));
        Assert.Equal(ErrorCode.RefereeClipVideoInvalid, foreign.Code);

        var twice = await Assert.ThrowsAsync<DomainException>(() => f.RateWithClips(f.ClubUser, f.Clip(100, 110), f.Clip(100.04m, 110)));
        Assert.Equal(ErrorCode.RefereeClipRepeated, twice.Code);
        Assert.Empty(f.Clips.Items);
        Assert.Empty(f.Referees.Ratings);
    }

    [Fact]
    public async Task Rating_clips_that_do_not_fit_in_the_club_space_save_neither_clip_nor_rating()
    {
        var f = new HighlightFixture { Stored = StorageUnits.Gb(50) };

        var error = await Assert.ThrowsAsync<ConflictException>(() => f.RateWithClips(f.ClubUser, f.Clip(100, 110)));

        Assert.Equal(ErrorCode.VideoClubStorageFull, error.Code);
        Assert.Empty(f.Clips.Items);
        Assert.Empty(f.Referees.Ratings);
        Assert.Contains(f.Alerts, a => a.Kind == AlertKind.VideoStorageLow);
    }

    [Fact]
    public async Task A_clip_attached_to_a_rating_stays_although_the_play_is_deleted_and_counts_for_the_club()
    {
        var f = new HighlightFixture { Stored = StorageUnits.Gb(10) };
        var play = await f.Create(f.CoachUser);
        f.Render(f.Clips.Items.Single(), "clubs/cd-vallobin/jugadas/golazo.mp4", sizeBytes: StorageUnits.Gb(1));
        await f.RateWithClips(f.ClubUser, f.Clip(754.34m, 769m));

        await f.Delete(f.CoachUser).Handle(new(play.Id), default);
        f.Clock.Advance(TimeSpan.FromHours(25));

        Assert.Equal(0, await f.Renderer().PurgeUnusedAsync(default));
        Assert.Single(f.Clips.Items);
        Assert.Empty(f.DeletedFiles);
        Assert.Equal(StorageUnits.Gb(11), (await f.Space.DescribeAsync(f.Club, f.License, default)).UsedBytes);
    }

    [Fact]
    public async Task Anyone_watches_a_ready_rating_clip_until_the_administration_withdraws_it()
    {
        var f = new HighlightFixture();
        await f.RateWithClips(f.ClubUser, f.Clip(100, 112));
        var file = f.Clips.Items.Single();
        var attached = Assert.Single(Assert.Single(f.Referees.Ratings).Clips);

        var early = await Assert.ThrowsAsync<ConflictException>(() => f.OpenRefereeClip(attached.Id));
        Assert.Equal(ErrorCode.RefereeClipNotReady, early.Code);

        f.Render(file, "clubs/cd-vallobin/jugadas/penalti.mp4");
        var stream = await f.OpenRefereeClip(attached.Id);
        Assert.Equal(new Uri("https://r2.example/clubs/cd-vallobin/jugadas/penalti.mp4"), stream.Redirect);

        f.Referees.Ratings.Single().HideClip(attached.Id, Guid.NewGuid(), f.Clock.GetUtcNow());
        var hidden = await Assert.ThrowsAsync<NotFoundException>(() => f.OpenRefereeClip(attached.Id));
        Assert.Equal(ErrorCode.RefereeClipNotFound, hidden.Code);
    }
}
