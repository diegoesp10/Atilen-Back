using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Common;
using Atilen.Application.Trainings;
using Atilen.Domain.Clubs;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Matches;
using Atilen.Domain.Squads;
using Atilen.Domain.Teams;

namespace Atilen.Application.Squads.Injuries;

internal static class InjuryProposalAccess
{
    public const string KeyPrefix = "injury-proposal:";

    public static string KeyFor(Guid proposalId) => $"{KeyPrefix}{proposalId:N}";

    // Las propuestas son para quien registra las lesiones: el club y el cuerpo técnico. El administrador las ve, solo para leer.
    public static async Task<Squad> SquadForManagerOrAdminAsync(
        ISquadStore squads, IClubStore clubs, ICurrentUser currentUser, Guid squadId, TimeProvider clock, CancellationToken cancellationToken)
    {
        var squad = await InjuryAccess.SquadForViewerAsync(squads, clubs, currentUser, squadId, clock, cancellationToken);
        if (!currentUser.IsAdmin && !await SquadAccess.IsManagerAsync(squad, currentUser, clock, clubs, cancellationToken))
            throw new ForbiddenException(ErrorCode.SquadManagersOnly);
        return squad;
    }

    public static async Task<InjuryProposal> PendingOfAsync(Squad squad, Guid proposalId, IInjuryProposalStore proposals, CancellationToken cancellationToken)
    {
        var proposal = await proposals.GetByIdAsync(proposalId, cancellationToken);
        if (proposal is null || proposal.SquadId != squad.Id)
            throw new NotFoundException(ErrorCode.InjuryProposalNotFound, proposalId);
        if (!proposal.IsPending)
            throw new ConflictException(ErrorCode.InjuryProposalDecided);
        return proposal;
    }

    // Las pendientes de los jugadores que siguen en la plantilla, la más reciente primero.
    public static async Task<IReadOnlyList<InjuryProposalDto>> ListAsync(
        Squad squad, IInjuryProposalStore proposals, IMatchStore matches, ITeamStore teams, IInjuryTypeStore types, IBodySiteStore sites,
        CancellationToken cancellationToken)
    {
        var players = squad.ActivePlayers.ToDictionary(p => p.Id);
        var pending = (await proposals.GetBySquadAsync(squad.Id, cancellationToken))
            .Where(p => p.IsPending && players.ContainsKey(p.SquadPlayerId))
            .ToList();
        if (pending.Count == 0) return [];

        var matchMap = (await matches.GetByIdsAsync(pending.Select(p => p.MatchId).Distinct(), cancellationToken)).ToDictionary(m => m.Id);
        var names = (await teams.GetByIdsAsync(matchMap.Values.SelectMany(m => new[] { m.HomeTeamId, m.AwayTeamId }).Distinct(), cancellationToken))
            .ToDictionary(t => t.Id, t => t.Name);
        var catalog = await types.GetAllAsync(cancellationToken);
        var anatomy = await sites.GetAllAsync(cancellationToken);

        return pending
            .Where(p => matchMap.ContainsKey(p.MatchId))
            .Select(p =>
            {
                var match = matchMap[p.MatchId];
                var suggested = InjuryTypeSuggester.Suggest($"{p.Phrase} {p.Excerpt}", catalog);
                var location = catalog.FirstOrDefault(t => t.Code == suggested) is { } type
                    ? InjuryLocationSuggester.Suggest(p.Phrase, type, anatomy)
                    : default;
                return new InjuryProposalDto(
                    p.Id, p.SquadPlayerId, players[p.SquadPlayerId].FullName, match.Id, match.Matchday, CallUps.DayOf(match.KickoffAt),
                    names.GetValueOrDefault(match.HomeTeamId, "?"), names.GetValueOrDefault(match.AwayTeamId, "?"),
                    p.Minute, p.Excerpt, p.Phrase, p.SourceUrl, suggested, location.Site?.Code, location.Side, p.DetectedAt);
            })
            .OrderByDescending(d => d.MatchDate)
            .ThenBy(d => d.PlayerName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }
}
