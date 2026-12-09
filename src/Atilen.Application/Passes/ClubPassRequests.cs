using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Common;
using Atilen.Application.Matches;
using Atilen.Domain.Clubs;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Matches;
using Atilen.Domain.Passes;
using Atilen.Domain.Teams;
using Atilen.Domain.Videos;

namespace Atilen.Application.Passes;

internal static class ClubPassRequests
{
    public static async Task<IReadOnlyList<ClubPassRequestDto>> MapAsync(
        Club club, IReadOnlyList<MatchPassRequest> list, IMatchStore matches, ITeamStore teams, IMatchVideoStore videos,
        IMatchPassStore passes, IMatchPassPriceStore prices, string currency, CancellationToken cancellationToken)
    {
        if (list.Count == 0) return [];

        var matchMap = (await matches.GetByIdsAsync(list.Select(r => r.MatchId), cancellationToken)).ToDictionary(m => m.Id);
        var teamMap = await PassContext.TeamsOfAsync(matchMap.Values, teams, cancellationToken);
        var videoKeys = (await videos.GetBySquadsAsync(list.Select(r => r.SquadId), cancellationToken))
            .Select(v => (v.SquadId, v.MatchId))
            .ToHashSet();
        var passMap = (await passes.GetByIdsAsync(list.Where(r => r.PassId != null).Select(r => r.PassId!.Value), cancellationToken))
            .ToDictionary(p => p.Id);

        var result = new List<ClubPassRequestDto>();
        foreach (var request in list.Where(r => matchMap.ContainsKey(r.MatchId)))
        {
            var price = await PassContext.PricesAsync(club, request.SquadId, request.MatchId, prices, cancellationToken);
            var pass = request.PassId is { } id ? passMap.GetValueOrDefault(id) : null;
            result.Add(new ClubPassRequestDto(
                request.Id, request.SquadId, request.TeamId, teamMap.GetValueOrDefault(request.TeamId)?.Name ?? "Equipo",
                MatchMapper.ToDto(matchMap[request.MatchId], teamMap), request.RequesterName, request.WantsSheet, request.WantsVideo,
                request.Message, request.Status, request.CreatedAt, request.DecidedAt, videoKeys.Contains((request.SquadId, request.MatchId)),
                price.Sheet, price.Video, currency, pass?.Code, pass?.IsRedeemed ?? false));
        }

        return result;
    }

    public static async Task<(Club Club, MatchPassRequest Request)> OwnedAsync(
        Guid requestId, ICurrentUser currentUser, IClubStore clubs, IMatchPassRequestStore requests, CancellationToken cancellationToken)
    {
        var club = await Resolvers.CurrentClubAsync(currentUser, clubs, cancellationToken);
        var request = await requests.GetByIdAsync(requestId, cancellationToken);
        if (request is null || request.ClubId != club.Id)
            throw new NotFoundException(ErrorCode.PassRequestNotFound, requestId);
        return (club, request);
    }
}
