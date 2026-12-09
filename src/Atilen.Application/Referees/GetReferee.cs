using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Application.Matches;
using Atilen.Application.Teams;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Competitions;
using Atilen.Domain.Matches;
using Atilen.Domain.Referees;
using Atilen.Domain.Teams;
using FluentValidation;

namespace Atilen.Application.Referees;

public sealed record GetRefereeQuery(Guid RefereeId) : IQuery<RefereeDetailDto>;

internal sealed class GetRefereeHandler(
    IRefereeStore referees, IMatchStore matches, ITeamStore teams, ICompetitionStore competitions, ITerritoryStore territories, RefereeClipCards clipCards)
    : IQueryHandler<GetRefereeQuery, RefereeDetailDto>
{
    private const int BestShown = 5;

    public async Task<RefereeDetailDto> Handle(GetRefereeQuery query, CancellationToken cancellationToken)
    {
        var referee = await referees.GetByIdAsync(query.RefereeId, cancellationToken)
            ?? throw new NotFoundException(ErrorCode.RefereeNotFound, query.RefereeId);

        var officials = await referees.GetOfficialsByRefereeAsync(referee.Id, cancellationToken);
        var ratings = await referees.GetRatingsByRefereeAsync(referee.Id, cancellationToken);
        var clips = await clipCards.ForAsync(ratings, cancellationToken);
        var matchMap = (await matches.GetByIdsAsync(officials.Select(o => o.MatchId).Concat(ratings.Select(r => r.MatchId)).Distinct(), cancellationToken))
            .ToDictionary(m => m.Id);
        var teamIds = matchMap.Values.SelectMany(m => new[] { m.HomeTeamId, m.AwayTeamId }).Concat(ratings.Select(r => r.TeamId)).Distinct();
        var teamMap = (await teams.GetByIdsAsync(teamIds, cancellationToken)).ToDictionary(t => t.Id);
        var categories = await RefereeCategories.BySeasonAsync(competitions, territories, cancellationToken);
        RefereeCategory? CategoryOf(Guid matchId) => matchMap.TryGetValue(matchId, out var m) ? categories.GetValueOrDefault(m.SeasonId) : null;

        RefereeRatingDto? ToDto(RefereeRating r)
        {
            if (!matchMap.TryGetValue(r.MatchId, out var m)) return null;
            var team = teamMap.GetValueOrDefault(r.TeamId);
            var category = CategoryOf(m.Id);
            return new RefereeRatingDto(
                m.Id, m.KickoffAt, teamMap.GetValueOrDefault(m.HomeTeamId)?.Name ?? "Local", teamMap.GetValueOrDefault(m.AwayTeamId)?.Name ?? "Visitante",
                category?.Key, category?.Name, r.TeamId, team?.Name ?? "Equipo", team?.CrestLink(), r.Role, r.Score, r.NoVote, r.PublicComment, r.CommentHidden,
                clips.Of(r), RefereeAccess.Rater(r), r.CreatedAt);
        }

        var ratingDtos = ratings.OrderByDescending(r => matchMap.GetValueOrDefault(r.MatchId)?.KickoffAt).ThenByDescending(r => r.CreatedAt)
            .Select(ToDto).OfType<RefereeRatingDto>().ToList();
        var best = ratingDtos.Where(r => r.Comment is not null || r.Clips.Any(c => !c.Hidden)).OrderByDescending(r => r.Score).ThenByDescending(r => r.KickoffAt).Take(BestShown).ToList();

        var distribution = Enumerable.Range(0, RefereeRating.MaxScore + 1).Select(score => ratings.Count(r => r.Score == score)).ToList();
        var stats = new RefereeStatsDto(
            officials.Select(o => o.MatchId).Distinct().Count(), RefereeAccess.Scored(ratings).Count(), RefereeAccess.Average(ratings), ratings.Count(r => r.NoVote), distribution);
        var byCategory = RefereeCategories.Ordered(
                officials
                    .Select(o => (Official: o, Category: CategoryOf(o.MatchId)))
                    .Where(x => x.Category is not null)
                    .GroupBy(x => (x.Category!.Key, Duty: x.Official.Role.Duty()))
                    .Select(g => (Category: g.First().Category!, g.Key.Duty, Games: g.Select(x => x.Official.MatchId).ToHashSet())),
                g => g.Category)
            .ThenBy(g => g.Duty)
            .Select(g =>
            {
                var notes = ratings.Where(r => g.Games.Contains(r.MatchId) && r.Role.Duty() == g.Duty).ToList();
                return new RefereeCategoryStatsDto(g.Category.Key, g.Category.Name, g.Duty, g.Games.Count, RefereeAccess.Scored(notes).Count(), RefereeAccess.Average(notes));
            })
            .ToList();
        var games = officials
            .Where(o => matchMap.ContainsKey(o.MatchId))
            .OrderByDescending(o => matchMap[o.MatchId].KickoffAt)
            .Select(o =>
            {
                var notes = ratings.Where(r => r.MatchId == o.MatchId).ToList();
                var category = CategoryOf(o.MatchId);
                return new RefereeMatchDto(
                    MatchMapper.ToDto(matchMap[o.MatchId], teamMap), category?.Key, category?.Name, o.Role, RefereeAccess.Scored(notes).Count(), RefereeAccess.Average(notes),
                    RefereeAccess.TeamRatings(notes, matchMap[o.MatchId], teamMap, clips));
            })
            .ToList();

        var profile = referee.Slug is { } slug ? $"https://www.futbolasturiano.es/official/{slug}/" : null;
        return new RefereeDetailDto(referee.Id, referee.Name, profile, stats, byCategory, best, ratingDtos, games);
    }
}
