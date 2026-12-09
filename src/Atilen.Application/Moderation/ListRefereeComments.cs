using Atilen.Application.Abstractions.Messaging;
using Atilen.Domain.Common;
using Atilen.Domain.Matches;
using Atilen.Domain.Moderation;
using Atilen.Domain.Referees;
using Atilen.Domain.Teams;
using FluentValidation;

namespace Atilen.Application.Moderation;

public sealed record ListRefereeCommentsQuery(CommentFilter? Filter = null, string? Search = null) : IQuery<RefereeCommentsDto>;

internal sealed class ListRefereeCommentsHandler(
    IRefereeStore referees, IMatchStore matches, ITeamStore teams, IForbiddenWordStore words) : IQueryHandler<ListRefereeCommentsQuery, RefereeCommentsDto>
{
    public async Task<RefereeCommentsDto> Handle(ListRefereeCommentsQuery query, CancellationToken cancellationToken)
    {
        var ratings = await referees.GetCommentedRatingsAsync(RefereeCommentRows.Max, cancellationToken);
        var rows = await RefereeCommentRows.BuildAsync(ratings, referees, matches, teams, await words.GetTermsAsync(cancellationToken), cancellationToken);

        var search = NameNormalizer.Normalize(query.Search);
        var shown = rows
            .Where(r => query.Filter switch
            {
                CommentFilter.Flagged => r.FlaggedTerms.Count > 0,
                CommentFilter.Hidden => r.Hidden,
                CommentFilter.Visible => !r.Hidden,
                _ => true,
            })
            .Where(r => search.Length == 0
                || new[] { r.Comment, r.RefereeName, r.TeamName, r.RatedBy.Name }.Any(text => NameNormalizer.Normalize(text).Contains(search, StringComparison.Ordinal)))
            .ToList();
        return new RefereeCommentsDto(rows.Count, rows.Count(r => r.FlaggedTerms.Count > 0), rows.Count(r => r.Hidden), shown);
    }
}
