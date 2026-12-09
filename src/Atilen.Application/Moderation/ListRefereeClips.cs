using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Referees;
using Atilen.Domain.Common;
using Atilen.Domain.Matches;
using Atilen.Domain.Moderation;
using Atilen.Domain.Referees;
using Atilen.Domain.Teams;
using FluentValidation;

namespace Atilen.Application.Moderation;

public sealed record ListRefereeClipsQuery(CommentFilter? Filter = null, string? Search = null) : IQuery<RefereeClipsAdminDto>;

internal sealed class ListRefereeClipsHandler(
    IRefereeStore referees, IMatchStore matches, ITeamStore teams, RefereeClipCards clipCards, IForbiddenWordStore words)
    : IQueryHandler<ListRefereeClipsQuery, RefereeClipsAdminDto>
{
    public async Task<RefereeClipsAdminDto> Handle(ListRefereeClipsQuery query, CancellationToken cancellationToken)
    {
        var ratings = await referees.GetRatingsWithClipsAsync(RefereeClipRows.MaxRatings, cancellationToken);
        var rows = await RefereeClipRows.BuildAsync(ratings, referees, matches, teams, clipCards, await words.GetTermsAsync(cancellationToken), cancellationToken);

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
                || new[] { r.Note ?? string.Empty, r.RefereeName, r.TeamName, r.RatedBy.Name }.Any(text => NameNormalizer.Normalize(text).Contains(search, StringComparison.Ordinal)))
            .ToList();
        return new RefereeClipsAdminDto(rows.Count, rows.Count(r => r.FlaggedTerms.Count > 0), rows.Count(r => r.Hidden), shown);
    }
}
