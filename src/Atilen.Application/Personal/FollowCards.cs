using Atilen.Application.Common;
using Atilen.Application.Matches;
using Atilen.Application.Teams;
using Atilen.Application.Teams.Roster;
using Atilen.Domain.Competitions;
using Atilen.Domain.Follows;
using Atilen.Domain.Matches;
using Atilen.Domain.OfficialSheets;
using Atilen.Domain.Standings;
using Atilen.Domain.Teams;
using FluentValidation;

namespace Atilen.Application.Personal;

// Las tarjetas del seguimiento. Lo de cada equipo y temporada es público e igual para todas las cuentas, así que se
// guarda como la ficha del equipo (PublicDataCache) hasta que cambian sus partidos, su clasificación o sus actas; el
// próximo partido se elige al leer, con la hora de ese momento.
internal sealed class FollowCards(
    ITeamStore teams,
    ICompetitionStore competitions,
    IStandingStore standings,
    IMatchStore matches,
    IOfficialSheetStore sheets,
    Seasons.ISeasonContext seasons,
    PublicDataCache cache,
    TimeProvider clock)
{
    // Solo valores: lo guardado en la caché no puede ser una entidad de la base.
    private sealed record TeamSeason(string CompetitionName, string SeasonLabel, StandingRow? Standing, IReadOnlyList<SeasonMatch> Matches);

    private sealed record StandingRow(int Position, int Played, int Points);

    private sealed record SeasonMatch(Guid Id, int Matchday, DateTimeOffset KickoffAt, MatchStatus Status, bool Home, TeamRefDto Opponent, int? GoalsFor, int? GoalsAgainst);

    public async Task<IReadOnlyList<FollowDto>> BuildAsync(IReadOnlyList<Follow> follows, CancellationToken cancellationToken)
    {
        if (follows.Count == 0) return [];

        var year = await seasons.SelectedAsync(cancellationToken);
        var now = clock.GetUtcNow();

        var teamCards = new Dictionary<Guid, FollowedTeamDto>();
        foreach (var team in await teams.GetByIdsAsync(follows.Select(f => f.TeamId).Distinct(), cancellationToken))
            teamCards[team.Id] = await TeamAsync(team, year, now, cancellationToken);

        // Una ficha oculta es la de un jugador que su club ha retirado de la plantilla publicada: no se enseña.
        var entryIds = follows.Where(f => f.RosterEntryId is not null).Select(f => f.RosterEntryId!.Value).Distinct().ToList();
        var entries = (await teams.GetRosterEntriesAsync(entryIds, cancellationToken)).Where(e => !e.Hidden).ToList();
        var players = new Dictionary<Guid, FollowedPlayerDto>();
        foreach (var group in entries.GroupBy(e => (e.TeamId, e.SeasonId)))
        {
            var people = await PeopleAsync(group.Key.TeamId, group.Key.SeasonId, cancellationToken);
            var competition = await competitions.GetBySeasonAsync(group.Key.SeasonId, cancellationToken);
            var label = competition?.Seasons.FirstOrDefault(s => s.Id == group.Key.SeasonId)?.Label;
            foreach (var entry in group)
                if (people.TryGetValue(entry.Id, out var person))
                    players[entry.Id] = person with { RosterEntryId = entry.Id, SeasonLabel = label };
        }

        return follows
            .Where(f => teamCards.ContainsKey(f.TeamId))
            .Select(f =>
            {
                var player = f.Kind == FollowKind.Player && f.RosterEntryId is { } id ? players.GetValueOrDefault(id) : null;
                return new FollowDto(
                    f.Id, f.Kind, f.Note, f.CreatedAt, f.UpdatedAt, teamCards[f.TeamId], player,
                    Withdrawn: f.Kind == FollowKind.Player && player is null);
            })
            .ToList();
    }

    private async Task<FollowedTeamDto> TeamAsync(Team team, SeasonYear? year, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var competition = await competitions.GetByTeamAsync(team.Id, year?.Id, cancellationToken);
        var season = competition is null ? null : Resolvers.SeasonFor(competition, year);
        if (competition is null || season is null)
            return new FollowedTeamDto(team.Id, team.Name, team.ShortName, team.CrestLink(), null, null, null, null, null, null, null);

        var data = await cache.GetAsync(
            $"follow-team:{team.Id:N}:{season.Id:N}",
            [PublicTags.Structure, PublicTags.Standings(season.Id), PublicTags.Matches(season.Id)],
            ct => TeamSeasonAsync(team.Id, competition, season, ct),
            cancellationToken);

        // En juego manda sobre el próximo; uno con la hora ya pasada y sin resultado no es ni el próximo ni el último.
        var next = data.Matches.Where(m => m.Status == MatchStatus.InProgress).MinBy(m => m.KickoffAt)
            ?? data.Matches.Where(m => m.Status == MatchStatus.Scheduled && m.KickoffAt > now).MinBy(m => m.KickoffAt);
        var last = data.Matches.Where(m => m.Status == MatchStatus.Played && m.GoalsFor is not null).MaxBy(m => m.KickoffAt);

        return new FollowedTeamDto(
            team.Id, team.Name, team.ShortName, team.CrestLink(), data.CompetitionName, data.SeasonLabel,
            data.Standing?.Position, data.Standing?.Played, data.Standing?.Points,
            next is null ? null : ToDto(next),
            last is null ? null : ToDto(last));
    }

    private async Task<TeamSeason> TeamSeasonAsync(Guid teamId, Competition competition, Season season, CancellationToken cancellationToken)
    {
        var standing = await standings.GetByTeamAsync(season.Id, teamId, cancellationToken);
        var list = await matches.GetTeamMatchesAsync(season.Id, teamId, cancellationToken);
        var opponents = (await teams.GetByIdsAsync(list.Select(m => m.IsHome(teamId) ? m.AwayTeamId : m.HomeTeamId).Distinct(), cancellationToken))
            .ToDictionary(t => t.Id);

        var rows = list.Select(m =>
        {
            var home = m.IsHome(teamId);
            var score = m.Score;
            return new SeasonMatch(
                m.Id, m.Matchday, m.KickoffAt, m.Status, home,
                MatchMapper.Ref(home ? m.AwayTeamId : m.HomeTeamId, opponents),
                score is null ? null : home ? score.Home : score.Away,
                score is null ? null : home ? score.Away : score.Home);
        }).ToList();

        return new TeamSeason(
            competition.Name, season.Label,
            standing is null ? null : new StandingRow(standing.Position, standing.Played, standing.Points),
            rows);
    }

    private static FollowedMatchDto ToDto(SeasonMatch match) => new(
        match.Id, match.Matchday, match.KickoffAt, match.Status, match.Home, match.Opponent, match.GoalsFor, match.GoalsAgainst,
        match is { GoalsFor: { } scored, GoalsAgainst: { } conceded }
            ? scored > conceded ? "W" : scored == conceded ? "D" : "L"
            : null);

    // Cada ficha de la plantilla publicada con los números de su persona (la web publica a algunos jugadores dos veces):
    // seguir cualquiera de sus fichas enseña lo mismo que su fila en la ficha del equipo.
    private Task<IReadOnlyDictionary<Guid, FollowedPlayerDto>> PeopleAsync(Guid teamId, Guid seasonId, CancellationToken cancellationToken) =>
        cache.GetAsync<IReadOnlyDictionary<Guid, FollowedPlayerDto>>(
            $"follow-roster:{teamId:N}:{seasonId:N}",
            [PublicTags.Structure, PublicTags.Matches(seasonId), PublicTags.Rosters, PublicTags.Sheets],
            async ct =>
            {
                var roster = await teams.GetRosterAsync(teamId, seasonId, ct);
                var people = await RosterSummary.PeopleAsync(teamId, seasonId, roster, matches, sheets, ct);
                return people
                    .SelectMany(p => p.Person.Entries.Select(e => new FollowedPlayerDto(
                        e.Id, p.Person.Main.FullName, p.Person.Position, null,
                        RosterSummary.Stats(p.Appearances), RosterSummary.ShirtNumbers(p.Appearances))))
                    .ToDictionary(p => p.RosterEntryId);
            },
            cancellationToken);
}
