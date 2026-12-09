using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Application.Matches;
using Atilen.Domain.Clubs;
using Atilen.Domain.Coaches;
using Atilen.Domain.Matches;
using Atilen.Domain.Passes;
using Atilen.Domain.Teams;

namespace Atilen.Application.Passes;

public sealed record ListMyPassesQuery : IQuery<MyPassesDto>;

// «Mis pases»: lo canjeado, lo que tiene por canjear (los pases que solo puede canjear esta cuenta: los de sus solicitudes
// aprobadas y los que le han mandado; los que caducaron o le retiraron antes de canjearlos salen marcados) y sus solicitudes.
internal sealed class ListMyPassesHandler(
    ICurrentUser currentUser,
    IMatchPassStore passes,
    IMatchPassRequestStore requests,
    IMatchStore matches,
    ITeamStore teams,
    IClubStore clubs,
    ICoachStore coaches,
    IClubPayoutAccountStore accounts,
    TimeProvider clock) : IQueryHandler<ListMyPassesQuery, MyPassesDto>
{
    public async Task<MyPassesDto> Handle(ListMyPassesQuery query, CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not { } userId) throw new UnauthenticatedException();

        var now = clock.GetUtcNow();
        var mine = (await passes.GetRedeemedByAsync(userId, cancellationToken)).Where(p => p.Grants(userId)).ToList();
        var asked = await requests.GetByRequesterAsync(userId, cancellationToken);
        var approved = (await passes.GetByIdsAsync(asked.Where(r => r.PassId != null).Select(r => r.PassId!.Value), cancellationToken))
            .ToDictionary(p => p.Id);
        var waiting = (await passes.GetForUserAsync(userId, cancellationToken)).Where(p => !p.IsRedeemed).ToList();

        var matchMap = (await matches.GetByIdsAsync(
                mine.Select(p => p.MatchId).Concat(asked.Select(r => r.MatchId)).Concat(waiting.Select(p => p.MatchId)), cancellationToken))
            .ToDictionary(m => m.Id);
        var teamMap = await PassContext.TeamsOfAsync(matchMap.Values, teams, cancellationToken);
        var toRedeem = await ToRedeemAsync(waiting.Where(p => matchMap.ContainsKey(p.MatchId)).ToList(), matchMap, teamMap, now, cancellationToken);

        var passList = mine
            .Where(p => matchMap.ContainsKey(p.MatchId))
            .OrderByDescending(p => matchMap[p.MatchId].KickoffAt)
            .Select(p => PassContext.ToMine(p, matchMap, teamMap))
            .ToList();

        var requestList = asked
            .Where(r => matchMap.ContainsKey(r.MatchId))
            .OrderBy(r => r.IsPending ? 0 : 1)
            .ThenByDescending(r => r.CreatedAt)
            .Select(r =>
            {
                var pass = r.PassId is { } id ? approved.GetValueOrDefault(id) : null;
                var open = pass?.StatusOn(now) == MatchPassStatus.Pending;
                return new MyPassRequestDto(
                    r.Id, r.SquadId, r.TeamId, teamMap.GetValueOrDefault(r.TeamId)?.Name ?? "Equipo", MatchMapper.ToDto(matchMap[r.MatchId], teamMap),
                    r.WantsSheet, r.WantsVideo, r.Message, r.Status, r.CreatedAt, r.DecidedAt,
                    open ? pass!.Code : null, pass?.PriceCents, pass?.IncludesSheet ?? false, pass?.IncludesVideo ?? false,
                    pass?.IsRedeemed ?? false);
            })
            .ToList();

        return new MyPassesDto(passList, requestList, toRedeem);
    }

    private async Task<IReadOnlyList<MyPendingPassDto>> ToRedeemAsync(
        IReadOnlyList<MatchPass> waiting, IReadOnlyDictionary<Guid, Match> matchMap, IReadOnlyDictionary<Guid, Team> teamMap, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (waiting.Count == 0) return [];

        var clubIds = waiting.Select(p => p.ClubId).Distinct().ToList();
        var clubNames = (await clubs.GetByIdsAsync(clubIds, cancellationToken)).ToDictionary(c => c.Id, c => c.Name);
        var coachNames = (await coaches.GetByIdsAsync(waiting.Where(p => p.CreatedByCoachId != null).Select(p => p.CreatedByCoachId!.Value), cancellationToken))
            .ToDictionary(c => c.Id, c => c.DisplayName);
        var canCharge = new Dictionary<Guid, bool>();
        foreach (var clubId in waiting.Where(p => !p.IsFree).Select(p => p.ClubId).Distinct())
            canCharge[clubId] = await PassSelling.CanChargeAsync(clubId, accounts, cancellationToken);

        return waiting
            .Select(p => (Pass: p, Status: p.StatusOn(now)))
            .OrderBy(x => x.Status == MatchPassStatus.Pending ? 0 : 1)
            .ThenBy(x => x.Status == MatchPassStatus.Pending ? x.Pass.ExpiresAt : DateTimeOffset.MaxValue)
            .ThenByDescending(x => x.Pass.CreatedAt)
            .Select(x => new MyPendingPassDto(
                x.Pass.Id, x.Pass.Code, x.Pass.SquadId, x.Pass.TeamId, teamMap.GetValueOrDefault(x.Pass.TeamId)?.Name ?? "Equipo",
                clubNames.GetValueOrDefault(x.Pass.ClubId) ?? "Club", MatchMapper.ToDto(matchMap[x.Pass.MatchId], teamMap),
                x.Pass.IncludesSheet, x.Pass.IncludesVideo, x.Pass.AllowsDownload, x.Pass.PriceCents, x.Pass.Currency, x.Status,
                x.Pass.CreatedAt, x.Pass.ExpiresAt, x.Pass.IsFree || canCharge.GetValueOrDefault(x.Pass.ClubId), x.Pass.RequestId is not null,
                x.Pass.RequestId is null && x.Pass.CreatedByCoachId is { } coachId ? coachNames.GetValueOrDefault(coachId) ?? "Técnico" : null))
            .ToList();
    }
}
