using System.ComponentModel;
using System.Security.Cryptography;
using System.Text;
using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Application.Licensing;
using Atilen.Application.Matches;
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

[Description("Un tipo de entrada de la taquilla con su precio en céntimos, las vendidas (a mano y en la puerta) y lo que suman.")]
public sealed record TicketSaleDto(Guid Id, string Name, int PriceCents, int Sold, long AmountCents);

[Description("Un tipo de entrada y su precio, para proponerlo en la siguiente taquilla.")]
public sealed record TicketTypeDto(string Name, int PriceCents);

public sealed record MatchAttendanceDto(
    Guid MatchId,
    Guid TeamId,
    string TeamName,
    MatchDto Match,
    [property: Description("El partido ya ha empezado.")]
    bool Started,
    [property: Description("Hoy es el día del partido (hora de España).")]
    bool IsToday,
    [property: Description("Ahora se puede abrir (o volver a abrir) la taquilla en directo: el día del partido, sin estar ya abierta y sin estar aplazado ni cancelado.")]
    bool CanOpen,
    [property: Description("Ahora se puede apuntar o corregir a mano: desde el día del partido y con la taquilla cerrada.")]
    bool CanRecord,
    [property: Description("Ya tiene taquilla: se abrió en directo o se apuntó a mano.")]
    bool Recorded,
    [property: Description("Preparada (tipos, precios o el enlace de la puerta) pero todavía sin abrir ni apuntar.")]
    bool Prepared,
    [property: Description("La taquilla en directo está abierta.")]
    bool IsOpen,
    DateTimeOffset? OpenedAt,
    DateTimeOffset? ClosedAt,
    [property: Description("Personas que entraron (con entrada y sin ella); null si no se ha apuntado.")]
    int? Spectators,
    [property: Description("Personas que entraron sin entrada (socios, invitados...).")]
    int FreeEntries,
    int TicketsSold,
    long RevenueCents,
    IReadOnlyList<TicketSaleDto> Tickets,
    string? Notes,
    DateTimeOffset? UpdatedAt,
    [property: Description("Tiene un enlace para la puerta.")]
    bool HasDoorLink,
    [property: Description("Huella de lo apuntado: se manda al corregir para no pisar lo que haya entrado entretanto.")]
    string Stamp,
    [property: Description("Si es un partido propio del club (amistoso, copa, torneo u otro), sus datos para cambiarlo; null en los de liga.")]
    OwnMatchDto? Own = null);

[Description("Un equipo del club con taquilla: los que cubre su licencia, con la liga que juega en la temporada que se está viendo.")]
public sealed record ClubAttendanceTeamDto(
    Guid TeamId,
    string TeamName,
    string ShortName,
    string? CrestUrl,
    [property: Description("La liga del equipo en la temporada que se está viendo; null si todavía no tiene (sus partidos propios se llevan igual).")]
    string? CompetitionName);

public sealed record ClubAttendanceDto(
    [property: Description("La temporada de la app que se está viendo.")]
    string? SeasonLabel,
    string Currency,
    [property: Description("Todos los equipos del club que lleva la taquilla, en el orden del club (el primer equipo primero), también con teamId.")]
    IReadOnlyList<ClubAttendanceTeamDto> Teams,
    [property: Description("Los partidos en casa de los equipos del club en la temporada (los de liga y los propios), del más reciente al más antiguo, sin los cancelados (salvo que tengan taquilla).")]
    IReadOnlyList<MatchAttendanceDto> Matches,
    [property: Description("Los tipos de entrada y precios de la última taquilla, para proponerlos en la siguiente.")]
    IReadOnlyList<TicketTypeDto> LastTickets);

[Description("Una línea al apuntar a mano: con el id de una que ya estaba se conserva (y sus toques de la puerta); sin él, es nueva.")]
public sealed record TicketSaleInput(Guid? Id, string Name, int PriceCents, int Sold);

public sealed record GetClubAttendanceQuery(Guid? TeamId) : IQuery<ClubAttendanceDto>;

public sealed record RecordMatchAttendanceCommand(Guid MatchId, int FreeEntries, IReadOnlyList<TicketSaleInput>? Tickets, string? Notes, string? Stamp)
    : ICommand<MatchAttendanceDto>;

public sealed record DeleteMatchAttendanceCommand(Guid MatchId) : ICommand<MatchAttendanceDto>;

internal sealed class RecordMatchAttendanceValidator : AbstractValidator<RecordMatchAttendanceCommand>
{
    public RecordMatchAttendanceValidator()
    {
        RuleFor(x => x.MatchId).NotEmpty();
        RuleFor(x => x.FreeEntries).InclusiveBetween(0, MatchAttendance.MaxPeople);
        RuleFor(x => x.Notes).MaximumLength(MatchAttendance.MaxNotesLength);
        RuleFor(x => x.Tickets!.Count).LessThanOrEqualTo(MatchAttendance.MaxTicketTypes).When(x => x.Tickets is not null).OverridePropertyName("tickets");
        RuleForEach(x => x.Tickets).ChildRules(ticket =>
        {
            ticket.RuleFor(t => t.Name).NotEmpty().MaximumLength(MatchAttendance.MaxTicketNameLength);
            ticket.RuleFor(t => t.PriceCents).InclusiveBetween(0, MatchAttendance.MaxPriceCents);
            ticket.RuleFor(t => t.Sold).InclusiveBetween(0, MatchAttendance.MaxTicketsPerType);
        });
    }
}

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

internal sealed class GetClubAttendanceHandler(
    ICurrentUser currentUser,
    IClubStore clubs,
    ILicenseGate licenses,
    ITeamStore teams,
    IMatchStore matches,
    IOwnMatchStore ownMatches,
    ICompetitionStore competitions,
    ISeasonContext seasons,
    IMatchAttendanceStore attendances,
    TimeProvider clock) : IQueryHandler<GetClubAttendanceQuery, ClubAttendanceDto>
{
    public async Task<ClubAttendanceDto> Handle(GetClubAttendanceQuery query, CancellationToken cancellationToken)
    {
        var club = await ClubAttendance.LicensedClubAsync(currentUser, clubs, licenses, clock, cancellationToken);
        var seasonsOfTeams = await ClubAttendance.HomeSeasonsAsync(club, query.TeamId, teams, matches, competitions, seasons, cancellationToken);
        var own = await ClubAttendance.OwnInSeasonAsync(club, query.TeamId, ownMatches, seasons, cancellationToken);
        var all = await attendances.GetByClubAsync(club.Id, cancellationToken);
        var byMatch = all.ToDictionary(a => a.EventId);
        var clubTeams = seasonsOfTeams.ToDictionary(s => s.Team.Id, s => s.Team);
        // Un partido cancelado no se enseña, salvo que ya tuviera taquilla (se suspendió con la gente dentro).
        var listed = seasonsOfTeams
            .SelectMany(s => s.Matches
                .Select(m => (s.Team, Match: HomeFixture.Of(m), Attendance: byMatch.GetValueOrDefault(m.Id)))
                .Where(x => x.Match.Status != MatchStatus.Cancelled || x.Attendance?.IsRecorded == true))
            .Concat(own
                .Where(m => clubTeams.ContainsKey(m.TeamId))
                .Select(m => (Team: clubTeams[m.TeamId], Match: HomeFixture.Of(m), Attendance: byMatch.GetValueOrDefault(m.Id))))
            .ToList();
        var entries = await attendances.EntryTotalsAsync(
            listed.Where(x => x.Attendance is not null).Select(x => x.Attendance!.Id).ToList(), null, cancellationToken);
        var teamMap = await ClubAttendance.TeamsOfAsync(listed.Select(x => x.Match), teams, cancellationToken);
        var now = clock.GetUtcNow();

        var rows = listed
            .Select(x => ClubAttendance.Row(x.Team, x.Match, x.Attendance,
                x.Attendance is null ? AttendanceEntryTotals.None : entries.GetValueOrDefault(x.Attendance.Id, AttendanceEntryTotals.None), teamMap, now))
            .OrderByDescending(r => r.Match.KickoffAt)
            .ToList();
        // Los tipos y precios de la última taquilla de cualquier temporada: lo normal es que se repitan.
        var last = all.Where(a => a.Tickets.Count > 0).OrderByDescending(a => a.UpdatedAt).FirstOrDefault();

        return new ClubAttendanceDto(
            (await seasons.SelectedAsync(cancellationToken))?.Label,
            ClubAttendance.Currency,
            seasonsOfTeams.Select(ClubAttendance.TeamDto).ToList(),
            rows,
            last is null ? [] : last.Tickets.OrderBy(t => t.Order).Select(t => new TicketTypeDto(t.Name, t.PriceCents)).ToList());
    }
}

// Apuntar o corregir a mano: las cifras quedan como se escriben. Los toques que llevaba de la puerta ya estaban sumados en
// lo que se corrige, así que pasan a formar parte de ellas y se borran. Si mientras se corregía entró más gente (o se
// corrigió en otro sitio), la huella ya no coincide y se avisa en vez de pisarlo.
internal sealed class RecordMatchAttendanceHandler(
    ICurrentUser currentUser,
    IClubStore clubs,
    ILicenseGate licenses,
    ITeamStore teams,
    HomeFixtures fixtures,
    IMatchAttendanceStore attendances,
    IUnitOfWork unitOfWork,
    TimeProvider clock) : ICommandHandler<RecordMatchAttendanceCommand, MatchAttendanceDto>
{
    public async Task<MatchAttendanceDto> Handle(RecordMatchAttendanceCommand command, CancellationToken cancellationToken)
    {
        var club = await ClubAttendance.LicensedClubAsync(currentUser, clubs, licenses, clock, cancellationToken);
        var (match, teamId) = await fixtures.OfClubAsync(club, command.MatchId, cancellationToken);
        var now = clock.GetUtcNow();
        if (!MatchAttendance.RecordsFor(match.KickoffAt, match.Status, now))
            throw new ConflictException(ErrorCode.AttendanceMatchNotStarted);

        var attendance = await attendances.GetAsync(club.Id, match.Id, cancellationToken);
        if (attendance?.IsOpen == true)
            throw new ConflictException(ErrorCode.AttendanceBoxOfficeOpen);
        var entries = attendance is null ? [] : await attendances.GetAllEntriesAsync(attendance.Id, cancellationToken);
        if (command.Stamp is { } stamp && stamp != ClubAttendance.StampOf(attendance, AttendanceEntryStamp.Of(entries)))
            throw new ConflictException(ErrorCode.AttendanceChanged);

        var isNew = attendance is null;
        attendance ??= match.NewAttendance(club.Id, teamId, now);
        attendance.Record(
            command.FreeEntries,
            (command.Tickets ?? []).Select(t => new TicketSaleDraft(t.Name, t.PriceCents, t.Sold, t.Id)).ToList(),
            command.Notes,
            now);
        if (isNew) attendances.Add(attendance);
        attendances.RemoveEntries(entries);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return await ClubAttendance.RowAsync(match, attendance.TeamId, attendance, attendances, teams, clock, cancellationToken);
    }
}

// Borrar la taquilla entera (lo apuntado, los toques de la puerta y su enlace). Abierta no se borra: primero se cierra.
internal sealed class DeleteMatchAttendanceHandler(
    ICurrentUser currentUser,
    IClubStore clubs,
    ILicenseGate licenses,
    ITeamStore teams,
    HomeFixtures fixtures,
    IMatchAttendanceStore attendances,
    IUnitOfWork unitOfWork,
    TimeProvider clock) : ICommandHandler<DeleteMatchAttendanceCommand, MatchAttendanceDto>
{
    public async Task<MatchAttendanceDto> Handle(DeleteMatchAttendanceCommand command, CancellationToken cancellationToken)
    {
        var club = await ClubAttendance.LicensedClubAsync(currentUser, clubs, licenses, clock, cancellationToken);
        var (match, teamId) = await fixtures.OfClubAsync(club, command.MatchId, cancellationToken);

        if (await attendances.GetAsync(club.Id, match.Id, cancellationToken) is { } attendance)
        {
            if (attendance.IsOpen) throw new ConflictException(ErrorCode.AttendanceBoxOfficeOpen);
            teamId = attendance.TeamId;
            attendances.Remove(attendance);
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        return await ClubAttendance.RowAsync(match, teamId, null, attendances, teams, clock, cancellationToken);
    }
}
