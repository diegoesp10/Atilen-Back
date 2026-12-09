using System.Security.Cryptography;
using System.Text;
using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Common;
using Atilen.Application.Licensing;
using Atilen.Application.Seasons;
using Atilen.Application.Teams;
using Atilen.Domain.Attendance;
using Atilen.Domain.Clubs;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Competitions;
using Atilen.Domain.Matches;
using Atilen.Domain.Teams;
using FluentValidation;

namespace Atilen.Application.Attendance;

// La taquilla es solo de la cuenta de club, con su licencia vigente, y solo de los partidos en casa de sus equipos: fuera
// no se cobra entrada. Sin licencia no se ve ni se exporta, pero lo apuntado se conserva para cuando la renueve.
internal static class ClubAttendance
{
    public const string Currency = "EUR";

    public static async Task<Club> LicensedClubAsync(
        ICurrentUser currentUser, IClubStore clubs, ILicenseGate licenses, TimeProvider clock, CancellationToken cancellationToken)
    {
        var club = await Resolvers.CurrentClubAsync(currentUser, clubs, cancellationToken);
        await EnsureLicensedAsync(club, licenses, clock, cancellationToken);
        return club;
    }

    public static async Task EnsureLicensedAsync(Club club, ILicenseGate licenses, TimeProvider clock, CancellationToken cancellationToken)
    {
        if (!(await licenses.EnsureForClubAsync(club, cancellationToken)).IsActiveOn(SquadAccess.Today(clock)))
            throw new ForbiddenException(ErrorCode.AttendanceLicenseRequired);
    }

    public sealed record TeamSeason(Team Team, Competition? Competition, IReadOnlyList<Match> Matches);

    // Los equipos que lleva la taquilla son los que cubre la licencia del club, en el orden en que los vinculó (el primer
    // equipo, que entra con el alta, primero). Cuando la suscripción cobre por equipo, el filtro va aquí.
    public static IReadOnlyList<Guid> TeamIdsOf(Club club) =>
        club.Teams.OrderBy(t => t.AddedAt).Select(t => t.TeamId).ToList();

    // Cada equipo del club con su liga en la temporada que se está viendo y, si es el pedido (o no se pide ninguno), sus
    // partidos en casa (también los cancelados: quien llama decide si se enseñan). Las ligas de todos van en una consulta.
    public static async Task<IReadOnlyList<TeamSeason>> HomeSeasonsAsync(
        Club club, Guid? teamId, ITeamStore teams, IMatchStore matches, ICompetitionStore competitions, ISeasonContext seasons, CancellationToken cancellationToken)
    {
        var ids = TeamIdsOf(club);
        if (teamId is { } asked && !ids.Contains(asked)) throw new ForbiddenException(ErrorCode.ClubTeamNotLinked);

        var teamMap = (await teams.GetByIdsAsync(ids, cancellationToken)).ToDictionary(t => t.Id);
        var year = await seasons.SelectedAsync(cancellationToken);
        var competitionByTeam = teamMap.Count == 0
            ? new Dictionary<Guid, Competition>()
            : await competitions.GetByTeamsAsync(teamMap.Keys, year?.Id, cancellationToken);

        var result = new List<TeamSeason>();
        foreach (var id in ids)
        {
            if (!teamMap.TryGetValue(id, out var team)) continue;
            var competition = competitionByTeam.GetValueOrDefault(id);
            // Un equipo sin liga en esa temporada (todavía sin calendario) no tiene partidos de liga que apuntar.
            var season = competition is null ? null : Resolvers.SeasonFor(competition, year);
            var list = season is null || (teamId is not null && teamId != id)
                ? []
                : (await matches.GetTeamMatchesAsync(season.Id, id, cancellationToken)).Where(m => m.IsHome(id)).ToList();
            result.Add(new TeamSeason(team, competition, list));
        }
        return result;
    }

    public static ClubAttendanceTeamDto TeamDto(TeamSeason season) =>
        new(season.Team.Id, season.Team.Name, season.Team.ShortName, season.Team.CrestLink(), season.Competition?.Name);

    // El equipo del club que juega en casa ese partido. Si el del club juega fuera, no hay taquilla que apuntar. Un partido
    // propio es siempre en casa, del equipo que se le puso (si sigue siendo del club).
    public static Guid HomeTeamOf(Club club, HomeFixture fixture)
    {
        if (fixture.Match is null)
        {
            OwnMatchRules.EnsureTeamOfClub(club, fixture.HomeTeamId);
            return fixture.HomeTeamId;
        }
        var match = fixture.Match;
        var ours = club.Teams.Select(t => t.TeamId).Where(match.Involves).ToList();
        if (ours.Count == 0) throw new ForbiddenException(ErrorCode.ClubTeamNotLinked);
        if (!ours.Contains(match.HomeTeamId)) throw new ConflictException(ErrorCode.AttendanceAwayMatch);
        return match.HomeTeamId;
    }

    // Los partidos propios que se ven con la temporada elegida: los de sus fechas y, si es la que está en curso, también los
    // que ya caen después (un amistoso de pretemporada antes de que exista la siguiente). Sin temporada, todos.
    public static async Task<IReadOnlyList<OwnMatch>> OwnInSeasonAsync(
        Club club, Guid? teamId, IOwnMatchStore ownMatches, ISeasonContext seasons, CancellationToken cancellationToken)
    {
        var all = (await ownMatches.GetByClubAsync(club.Id, cancellationToken))
            .Where(m => (teamId is null || m.TeamId == teamId) && club.Teams.Any(t => t.TeamId == m.TeamId))
            .ToList();
        var selected = await seasons.SelectedAsync(cancellationToken);
        if (selected is null) return all;
        var isCurrent = (await seasons.CurrentAsync(cancellationToken))?.Id == selected.Id;
        return all.Where(m =>
        {
            var day = SpainTime.Today(m.KickoffAt);
            return selected.Covers(day) || (isCurrent && day > selected.EndsOn);
        }).ToList();
    }

    public sealed record Figures(IReadOnlyList<TicketSaleDto> Tickets, int Free, int TicketsSold, long RevenueCents)
    {
        public int People => Free + TicketsSold;
    }

    // Lo apuntado a mano más los toques de la puerta, tipo por tipo.
    public static Figures FiguresOf(MatchAttendance? attendance, AttendanceEntryTotals entries)
    {
        if (attendance is null) return new([], 0, 0, 0);
        var tickets = attendance.Tickets
            .OrderBy(t => t.Order)
            .Select(t =>
            {
                var sold = t.Sold + entries.Of(t.Id);
                return new TicketSaleDto(t.Id, t.Name, t.PriceCents, sold, (long)t.PriceCents * sold);
            })
            .ToList();
        return new(tickets, attendance.FreeEntries + entries.Free, tickets.Sum(t => t.Sold), tickets.Sum(t => t.AmountCents));
    }

    // Cambia con cualquier cosa que se vea de la taquilla: abrirla, cerrarla, corregirla, los tipos, el enlace de la puerta y
    // cada toque o «Deshacer» de cualquier móvil.
    public static string StampOf(MatchAttendance? attendance, AttendanceEntryStamp entries)
    {
        if (attendance is null) return "0";
        var text = string.Join('|',
            attendance.Id, attendance.UpdatedAt.UtcTicks, attendance.OpenedAt?.UtcTicks, attendance.ClosedAt?.UtcTicks,
            attendance.CorrectedAt?.UtcTicks, entries.Recorded, entries.Undone, entries.LastRecordedAt?.UtcTicks, entries.LastUndoneAt?.UtcTicks);
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..16];
    }

    public static MatchAttendanceDto Row(
        Team team, HomeFixture match, MatchAttendance? attendance, AttendanceEntryTotals entries, IReadOnlyDictionary<Guid, Team> teamMap, DateTimeOffset now)
    {
        var figures = FiguresOf(attendance, entries);
        var recorded = attendance?.IsRecorded ?? false;
        var open = attendance?.IsOpen ?? false;
        return new(match.Id, team.Id, team.Name, match.ToDto(teamMap),
            match.KickoffAt <= now,
            SpainTime.Today(match.KickoffAt) == SpainTime.Today(now),
            MatchAttendance.OpensFor(match.KickoffAt, match.Status, now) && !open,
            MatchAttendance.RecordsFor(match.KickoffAt, match.Status, now) && !open,
            recorded,
            attendance is not null && !recorded,
            open,
            attendance?.OpenedAt,
            attendance?.ClosedAt,
            recorded ? figures.People : null,
            figures.Free,
            figures.TicketsSold,
            figures.RevenueCents,
            figures.Tickets,
            attendance?.Notes,
            attendance?.UpdatedAt,
            attendance?.DoorToken is not null,
            StampOf(attendance, entries.Stamp),
            match.OwnDto);
    }

    public static async Task<IReadOnlyDictionary<Guid, Team>> TeamsOfAsync(IEnumerable<HomeFixture> list, ITeamStore teams, CancellationToken cancellationToken) =>
        (await teams.GetByIdsAsync(list.SelectMany(m => m.TeamIds).Distinct(), cancellationToken)).ToDictionary(t => t.Id);

    public static async Task<MatchAttendanceDto> RowAsync(
        HomeFixture match, Guid teamId, MatchAttendance? attendance, IMatchAttendanceStore attendances, ITeamStore teams, TimeProvider clock, CancellationToken cancellationToken)
    {
        var teamMap = await TeamsOfAsync([match], teams, cancellationToken);
        var team = teamMap.GetValueOrDefault(teamId) ?? throw new NotFoundException(ErrorCode.TeamNotFound, teamId);
        var entries = attendance is null
            ? AttendanceEntryTotals.None
            : (await attendances.EntryTotalsAsync([attendance.Id], null, cancellationToken)).GetValueOrDefault(attendance.Id, AttendanceEntryTotals.None);
        return Row(team, match, attendance, entries, teamMap, clock.GetUtcNow());
    }
}
