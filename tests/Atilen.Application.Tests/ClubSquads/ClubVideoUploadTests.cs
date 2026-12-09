using Atilen.Application.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Videos;

namespace Atilen.Application.Tests.ClubSquads;

// Subir el vídeo de un partido: no antes de jugarlo y no el club.
public class ClubVideoUploadTests
{
    [Fact]
    public async Task The_video_of_a_match_not_played_yet_cannot_be_uploaded()
    {
        var f = new ClubSquadFixture();

        var error = await Assert.ThrowsAsync<ConflictException>(() =>
            f.BeginUpload(f.CoachUser).Handle(new(f.Squad.Id, f.Upcoming.Id, VideoPart.Full, "partido.mp4", "video/mp4", 1_000_000), default));

        Assert.Equal(ErrorCode.VideoMatchNotPlayed, error.Code);
        Assert.Equal(0, f.Saves);
    }

    [Fact]
    public async Task The_club_cannot_upload_the_video_of_its_team()
    {
        var f = new ClubSquadFixture();

        var error = await Assert.ThrowsAsync<ForbiddenException>(() =>
            f.BeginUpload(f.ClubUser).Handle(new(f.Squad.Id, f.Played.Id, VideoPart.Full, "partido.mp4", "video/mp4", 1_000_000), default));

        Assert.Equal(ErrorCode.SquadClubReadOnly, error.Code);
        Assert.Equal(0, f.Saves);
    }
}
