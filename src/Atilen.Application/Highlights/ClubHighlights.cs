using System.ComponentModel;
using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Application.Licensing;
using Atilen.Application.Videos;
using Atilen.Domain.Clubs;
using Atilen.Domain.Highlights;
using Atilen.Domain.Players;
using Atilen.Domain.Squads;
using Atilen.Domain.Teams;

namespace Atilen.Application.Highlights;

public sealed record ClubHighlightPlayerDto(
    Guid PlayerId,
    string Name,
    Position? Position,
    [property: Description("Sigue en algún equipo del club. Si no, sus jugadas ya no le cuentan al club: pasaron a su cuenta al irse.")]
    bool InClub,
    [property: Description("Las suyas que cubre ahora el club (de las PerPlayer que le cubre a la vez).")]
    int Covered,
    [property: Description("Sus jugadas recortadas de vídeos del club, de la más nueva a la más antigua; también las que cubre su licencia.")]
    IReadOnlyList<HighlightDto> Highlights);

public sealed record ClubHighlightTeamDto(Guid TeamId, string TeamName, IReadOnlyList<ClubHighlightPlayerDto> Players);

public sealed record ClubHighlightsDto(
    [property: Description("Jugadas que la licencia del club cubre a cada jugador a la vez.")]
    int PerPlayer,
    [property: Description("Las que cubre ahora el club entre todos sus jugadores.")]
    int Covered,
    [property: Description("Cada equipo con sus jugadores con cuenta en la app, también los que no tienen ninguna.")]
    IReadOnlyList<ClubHighlightTeamDto> Teams,
    [property: Description("Jugadores que ya no están en el club y siguen teniendo jugadas de sus vídeos: ya no le cuentan.")]
    IReadOnlyList<ClubHighlightPlayerDto> Former);

// Las jugadas destacadas de los jugadores del club: cuántas les cubre la licencia y cuáles son (salen de sus propios
// vídeos). Solo la cuenta del club; las del cuerpo técnico no salen aquí.
public sealed record GetClubHighlightsQuery : IQuery<ClubHighlightsDto>;

internal sealed class GetClubHighlightsHandler(
    ICurrentUser currentUser,
    IClubStore clubs,
    ISquadStore squads,
    ITeamStore teams,
    IPlayerStore players,
    IHighlightStore highlights,
    HighlightCards cards,
    ILicensingCatalog catalog) : IQueryHandler<GetClubHighlightsQuery, ClubHighlightsDto>
{
    public async Task<ClubHighlightsDto> Handle(GetClubHighlightsQuery query, CancellationToken cancellationToken)
    {
        var club = await Resolvers.CurrentClubAsync(currentUser, clubs, cancellationToken);
        var perPlayer = (await catalog.GetAsync(cancellationToken)).HighlightsPerPlayer;
        var teamIds = ClubVideoSpace.TeamIds(club);
        if (teamIds.Count == 0) return new ClubHighlightsDto(perPlayer, 0, [], []);

        // Cada jugador con cuenta, una vez, en el equipo de la plantilla más reciente en la que está en activo.
        var members = (await squads.GetByTeamIdsAsync(teamIds, cancellationToken))
            .OrderByDescending(s => s.CreatedAt)
            .SelectMany(s => s.ActivePlayers.Where(p => p.PlayerId is not null).Select(p => (s.TeamId, Entry: p)))
            .DistinctBy(m => m.Entry.PlayerId)
            .ToList();

        var owned = (await highlights.GetOfPlayersByTeamsAsync(teamIds, cancellationToken)).OrderByDescending(h => h.CreatedAt).ToList();
        var dtos = (await cards.ManyAsync(owned, cancellationToken)).ToDictionary(d => d.Id);
        var byPlayer = owned.GroupBy(h => h.OwnerPlayerId!.Value).ToDictionary(g => g.Key, g => g.ToList());

        ClubHighlightPlayerDto Row(Guid playerId, string name, Position? position, bool inClub)
        {
            var list = byPlayer.GetValueOrDefault(playerId) ?? [];
            return new ClubHighlightPlayerDto(playerId, name, position, inClub, list.Count(h => h.CoveredByClubId == club.Id),
                list.Select(h => dtos.GetValueOrDefault(h.Id)).OfType<HighlightDto>().ToList());
        }

        var teamNames = (await teams.GetByIdsAsync(teamIds, cancellationToken)).ToDictionary(t => t.Id, t => t.Name);
        var teamRows = members
            .GroupBy(m => m.TeamId)
            .Select(g => new ClubHighlightTeamDto(g.Key, teamNames.GetValueOrDefault(g.Key) ?? "Equipo", g
                .Select(m => Row(m.Entry.PlayerId!.Value, m.Entry.FullName, m.Entry.Position, true))
                .OrderByDescending(r => r.Covered).ThenBy(r => r.Name, StringComparer.CurrentCulture)
                .ToList()))
            .OrderBy(t => t.TeamName, StringComparer.CurrentCulture)
            .ToList();

        var memberIds = members.Select(m => m.Entry.PlayerId!.Value).ToHashSet();
        var formerIds = byPlayer.Keys.Where(id => !memberIds.Contains(id)).ToList();
        var formerAccounts = formerIds.Count == 0 ? [] : (await players.GetByIdsAsync(formerIds, cancellationToken)).ToDictionary(p => p.Id);
        var former = formerIds
            .Select(id => formerAccounts.TryGetValue(id, out var account)
                ? Row(id, account.DisplayName, account.Position, false)
                : Row(id, "Jugador", null, false))
            .OrderBy(r => r.Name, StringComparer.CurrentCulture)
            .ToList();

        return new ClubHighlightsDto(perPlayer, teamRows.Sum(t => t.Players.Sum(p => p.Covered)), teamRows, former);
    }
}
