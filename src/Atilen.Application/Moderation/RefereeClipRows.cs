using Atilen.Application.Referees;
using Atilen.Domain.Highlights;
using Atilen.Domain.Matches;
using Atilen.Domain.Moderation;
using Atilen.Domain.Referees;
using Atilen.Domain.Teams;

namespace Atilen.Application.Moderation;

internal static class RefereeClipRows
{
    public const int MaxRatings = 300;

    public static async Task<IReadOnlyList<RefereeClipAdminDto>> BuildAsync(
        IReadOnlyList<RefereeRating> ratings, IRefereeStore referees, IMatchStore matches, ITeamStore teams, RefereeClipCards clipCards,
        IReadOnlyList<string> terms, CancellationToken cancellationToken)
    {
        var context = await RatingRowContext.LoadAsync(ratings, referees, matches, teams, cancellationToken);
        var files = await clipCards.ForAsync(ratings, cancellationToken);
        return ratings
            .SelectMany(r => r.Clips.OrderBy(c => c.Position).Select(c => (Rating: r, Clip: c)))
            .Select(x =>
            {
                var (rating, clip) = x;
                var (kickoffAt, home, away) = context.Fixture(rating);
                var file = files.ClipOf(clip);
                return new RefereeClipAdminDto(
                    clip.Id, rating.Id, rating.RefereeId, context.RefereeName(rating), rating.MatchId, kickoffAt, home, away, context.Team(rating.TeamId),
                    RefereeAccess.Rater(rating), rating.Role, rating.Score, clip.Verdict, clip.Call, clip.Minute, clip.Note,
                    file?.DurationSeconds ?? 0, file?.Status ?? HighlightClipStatus.Failed, clip.Hidden, clip.HiddenAt,
                    ProfanityFilter.Find(clip.Note, terms), rating.CreatedAt);
            })
            .ToList();
    }
}
