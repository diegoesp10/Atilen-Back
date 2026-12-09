using Atilen.Domain.Matches;
using Atilen.Domain.Referees;

namespace Atilen.Application.Tests.Support;

// Almacén de árbitros en memoria para los tests.
internal sealed class InMemoryRefereeStore : IRefereeStore
{
    public List<Referee> Referees { get; } = [];
    public List<MatchOfficial> Officials { get; } = [];
    public List<MatchOfficialLookup> Lookups { get; } = [];
    public List<RefereeRating> Ratings { get; } = [];
    public List<Match> Matches { get; } = [];
    public List<RefereeDesignation> Designations { get; } = [];

    public Task<Referee?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) => Task.FromResult(Referees.FirstOrDefault(r => r.Id == id));
    public Task<IReadOnlyList<Referee>> GetByIdsAsync(IEnumerable<Guid> ids, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Referee>>(Referees.Where(r => ids.Contains(r.Id)).ToList());
    public Task<Referee?> GetByNormalizedNameAsync(string normalizedName, CancellationToken cancellationToken = default) =>
        Task.FromResult(Referees.FirstOrDefault(r => r.NormalizedName == normalizedName));
    public Task<IReadOnlyList<Referee>> GetAllAsync(CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<Referee>>(Referees.ToList());
    public void Add(Referee referee) => Referees.Add(referee);

    public Task<IReadOnlyList<MatchOfficial>> GetOfficialsAsync(Guid matchId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<MatchOfficial>>(Officials.Where(o => o.MatchId == matchId).ToList());
    public Task<IReadOnlyList<MatchOfficial>> GetOfficialsByMatchesAsync(IEnumerable<Guid> matchIds, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<MatchOfficial>>(Officials.Where(o => matchIds.Contains(o.MatchId)).ToList());
    public Task<IReadOnlyList<MatchOfficial>> GetOfficialsByRefereeAsync(Guid refereeId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<MatchOfficial>>(Officials.Where(o => o.RefereeId == refereeId).ToList());
    public Task<IReadOnlyList<MatchOfficial>> GetAllOfficialsAsync(CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<MatchOfficial>>(Officials.ToList());
    public void AddOfficial(MatchOfficial official) => Officials.Add(official);
    public Task<IReadOnlyList<RefereeDesignation>> GetDesignationsAsync(Guid matchId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<RefereeDesignation>>(Designations.Where(d => d.MatchId == matchId).ToList());
    public void AddDesignation(RefereeDesignation designation) => Designations.Add(designation);
    public void RemoveDesignation(RefereeDesignation designation) => Designations.Remove(designation);
    public Task<IReadOnlyList<OfficialAppearanceRow>> GetAllAppearancesAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<OfficialAppearanceRow>>(Officials
            .Select(o => (Official: o, Match: Matches.FirstOrDefault(m => m.Id == o.MatchId)))
            .Select(x => new OfficialAppearanceRow(x.Official.MatchId, x.Official.RefereeId, x.Official.Role, x.Match?.SeasonId, x.Match?.KickoffAt))
            .ToList());

    public Task<IReadOnlyList<Guid>> GetMatchesWithOfficialsAsync(IEnumerable<Guid> teamIds, DateTimeOffset since, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Guid>>(Officials.Select(o => o.MatchId).Distinct().ToList());
    public Task<IReadOnlyList<OfficialsSource>> GetSheetsWithoutOfficialsAsync(string sheetProvider, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<OfficialsSource>>([]);
    public Task<IReadOnlyList<OfficialsSource>> GetMatchesToLookUpAsync(string provider, DateTimeOffset now, TimeSpan retryAfter, int maxAttempts, int max, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<OfficialsSource>>([]);
    public Task<MatchOfficialLookup?> GetLookupAsync(Guid matchId, CancellationToken cancellationToken = default) => Task.FromResult(Lookups.FirstOrDefault(l => l.MatchId == matchId));
    public void AddLookup(MatchOfficialLookup lookup) => Lookups.Add(lookup);

    public Task<IReadOnlyList<RefereeRating>> GetRatingsByMatchesAsync(IEnumerable<Guid> matchIds, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<RefereeRating>>(Ratings.Where(r => matchIds.Contains(r.MatchId)).ToList());
    public Task<IReadOnlyList<RefereeRating>> GetRatingsByRefereeAsync(Guid refereeId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<RefereeRating>>(Ratings.Where(r => r.RefereeId == refereeId).ToList());
    public Task<IReadOnlyList<RefereeRating>> GetAllRatingsAsync(CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<RefereeRating>>(Ratings.ToList());
    public Task<IReadOnlyList<RatingScoreRow>> GetAllScoresAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<RatingScoreRow>>(Ratings.Where(r => r.Score is not null).Select(r => new RatingScoreRow(r.MatchId, r.RefereeId, r.Score!.Value)).ToList());
    public Task<IReadOnlyList<RoleScoreTotal>> GetScoreTotalsAsync(IEnumerable<Guid> refereeIds, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<RoleScoreTotal>>(Ratings
            .Where(r => refereeIds.Contains(r.RefereeId) && r.Score is not null)
            .GroupBy(r => (r.RefereeId, r.Role))
            .Select(g => new RoleScoreTotal(g.Key.RefereeId, g.Key.Role, g.Count(), g.Sum(r => r.Score!.Value)))
            .ToList());
    public void AddRating(RefereeRating rating) => Ratings.Add(rating);
    public Task<RefereeRating?> GetRatingByIdAsync(Guid id, CancellationToken cancellationToken = default) => Task.FromResult(Ratings.FirstOrDefault(r => r.Id == id));
    public Task<RefereeRating?> GetRatingByClipAsync(Guid ratingClipId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Ratings.FirstOrDefault(r => r.Clips.Any(c => c.Id == ratingClipId)));
    public Task<IReadOnlyList<RefereeRating>> GetRatingsWithClipsAsync(int max, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<RefereeRating>>(Ratings.Where(r => r.Clips.Count > 0).OrderByDescending(r => r.CreatedAt).Take(max).ToList());
    public Task<IReadOnlyList<RefereeRating>> GetCommentedRatingsAsync(int max, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<RefereeRating>>(Ratings.Where(r => r.Comment != null).OrderByDescending(r => r.CreatedAt).Take(max).ToList());
}
