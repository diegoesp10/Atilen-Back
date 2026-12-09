using Atilen.Application.Referees;
using Atilen.Domain.Matches;
using Atilen.Domain.Moderation;
using Atilen.Domain.Referees;
using Atilen.Domain.Teams;

namespace Atilen.Application.Moderation;

internal static class RefereeCommentRows
{
    public const int Max = 500;

    public static async Task<IReadOnlyList<RefereeCommentAdminDto>> BuildAsync(
        IReadOnlyList<RefereeRating> ratings, IRefereeStore referees, IMatchStore matches, ITeamStore teams, IReadOnlyList<string> terms,
        CancellationToken cancellationToken)
    {
        var context = await RatingRowContext.LoadAsync(ratings, referees, matches, teams, cancellationToken);
        return ratings
            .Select(r =>
            {
                var (kickoffAt, home, away) = context.Fixture(r);
                return new RefereeCommentAdminDto(
                    r.Id, r.RefereeId, context.RefereeName(r), r.MatchId, kickoffAt, home, away, context.Team(r.TeamId),
                    RefereeAccess.Rater(r), r.Role, r.Score, r.Comment ?? string.Empty, r.CommentHidden, r.CommentHiddenAt,
                    ProfanityFilter.Find(r.Comment, terms), r.CreatedAt);
            })
            .ToList();
    }
}
