using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Application.OfficialSheets;
using Atilen.Domain.Clubs;
using Atilen.Domain.Matches;
using Atilen.Domain.OfficialSheets;
using Atilen.Domain.Squads;

namespace Atilen.Application.Squads.Injuries;

public sealed record ListMatchInjuriesQuery(Guid SquadId, Guid MatchId) : IQuery<IReadOnlyList<MatchInjuryDto>>;

// Las lesiones de un partido para sus sucesos: las que se hicieron en él (cada uno ve las que puede ver de las lesiones de
// la plantilla) y, al club, al cuerpo técnico y al administrador, también las posibles de la crónica de quien no tiene ya
// una de ese partido. Cada una con su línea del acta, buscada con el mismo cruce de nombres que el resto de la app, y el
// minuto: el de la crónica o, si no lo contó, el de cuando dejó el campo según el acta.
internal sealed class ListMatchInjuriesHandler(
    ICurrentUser currentUser, ISquadStore squads, IClubStore clubs, IInjuryProposalStore proposals, IInjuryStore injuries, IMatchStore matches,
    IOfficialSheetStore sheets, TimeProvider clock)
    : IQueryHandler<ListMatchInjuriesQuery, IReadOnlyList<MatchInjuryDto>>
{
    public async Task<IReadOnlyList<MatchInjuryDto>> Handle(ListMatchInjuriesQuery query, CancellationToken cancellationToken)
    {
        var squad = await InjuryAccess.SquadForViewerAsync(squads, clubs, currentUser, query.SquadId, clock, cancellationToken);
        var visible = await InjuryAccess.VisibleSquadPlayersAsync(squad, currentUser, clock, clubs, cancellationToken);
        var managers = currentUser.IsAdmin || await SquadAccess.IsManagerAsync(squad, currentUser, clock, clubs, cancellationToken);

        var linked = (await injuries.GetBySquadAsync(squad.Id, cancellationToken))
            .Where(i => i.MatchId == query.MatchId && visible(i.SquadPlayerId))
            .ToList();
        var found = (await proposals.GetByMatchesAsync([query.MatchId], cancellationToken))
            .Where(p => p.SquadId == squad.Id && visible(p.SquadPlayerId))
            .ToList();
        var pending = managers ? found.Where(p => p.IsPending && linked.All(i => i.SquadPlayerId != p.SquadPlayerId)).ToList() : [];
        if (linked.Count == 0 && pending.Count == 0) return [];

        var players = squad.Players.ToDictionary(p => p.Id);
        var lines = await LinesAsync(squad, query.MatchId, cancellationToken);
        var list = new List<MatchInjuryDto>();
        foreach (var injury in linked)
        {
            if (!players.TryGetValue(injury.SquadPlayerId, out var player)) continue;
            var proposal = found.FirstOrDefault(p => p.SquadPlayerId == player.Id);
            var line = lines.GetValueOrDefault(player.Id);
            list.Add(new MatchInjuryDto(
                player.Id, player.FullName, proposal?.Minute ?? line?.MinuteOut, injury.Reason ?? proposal?.Phrase ?? string.Empty, true, injury.Id,
                proposal?.Id, injury.TypeDefinition.Label, line?.Id, injury.Location));
        }
        foreach (var proposal in pending)
        {
            if (!players.TryGetValue(proposal.SquadPlayerId, out var player)) continue;
            list.Add(new MatchInjuryDto(
                player.Id, player.FullName, proposal.Minute, proposal.Phrase, false, null, proposal.Id, null, lines.GetValueOrDefault(player.Id)?.Id));
        }
        return list.OrderBy(i => i.Minute ?? int.MaxValue).ThenBy(i => i.PlayerName, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    private async Task<IReadOnlyDictionary<Guid, OfficialSheetLine>> LinesAsync(Squad squad, Guid matchId, CancellationToken cancellationToken)
    {
        var match = await matches.GetByIdAsync(matchId, cancellationToken);
        MatchSide? side = match is null ? null : match.HomeTeamId == squad.TeamId ? MatchSide.Home : match.AwayTeamId == squad.TeamId ? MatchSide.Away : null;
        if (side is null) return new Dictionary<Guid, OfficialSheetLine>();

        var sheet = (await sheets.GetAvailableLinesByMatchIdsAsync([matchId], cancellationToken)).FirstOrDefault();
        if (sheet is null) return new Dictionary<Guid, OfficialSheetLine>();
        return SheetMatcher.Match(squad.Players, sheet.LinesOf(side.Value));
    }
}
