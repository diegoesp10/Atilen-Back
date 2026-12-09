using System.ComponentModel;
using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Application.Highlights;
using Atilen.Application.Teams;
using Atilen.Application.Videos;
using Atilen.Domain.Clubs;
using Atilen.Domain.Coaches;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Highlights;
using Atilen.Domain.Licensing;
using Atilen.Domain.Squads;
using Atilen.Domain.Teams;

namespace Atilen.Application.Licensing;

public sealed record SubscriptionSeatDto(
    Guid AppointmentId,
    Guid TeamId,
    string TeamName,
    [property: Description("El técnico: el nombre de su cuenta si ya ha canjeado el nombramiento; si no, el que puso el club.")]
    string CoachName,
    [property: Description("Su perfil, si ya ha canjeado el nombramiento.")]
    Guid? CoachId,
    StaffRole Role,
    [property: Description("Pending (sin canjear todavía: ocupa la plaza igual) o Active.")]
    AppointmentStatus Status,
    DateOnly ValidFrom,
    DateOnly ValidUntil);

public sealed record SubscriptionHighlightsDto(
    [property: Description("Jugadas que la licencia cubre a cada jugador a la vez.")]
    int PerPlayer,
    [property: Description("Jugadas que puede tener cada miembro del cuerpo técnico; el club se las cubre todas.")]
    int PerStaff,
    [property: Description("Las de sus jugadores que cubre ahora el club.")]
    int Players,
    [property: Description("Las de su cuerpo técnico que cubre ahora el club.")]
    int Staff);

public sealed record ClubSubscriptionDto(
    [property: Description("La licencia del club entera: facturación, renovación, técnicos, equipos y espacio de vídeo.")]
    ClubLicenseDto License,
    [property: Description("Quién ocupa cada licencia de técnico: los nombramientos de la temporada, vigentes o pendientes de canjear, de todos sus equipos (los que cuenta StaffInUse), del primer equipo a los filiales.")]
    IReadOnlyList<SubscriptionSeatDto> Seats,
    SubscriptionHighlightsDto Highlights);

public sealed record CoachSeatDto(
    Guid TeamId,
    string TeamName,
    string? TeamCrestUrl,
    Guid SquadId,
    [property: Description("Su función según el nombramiento del club; null si está en el cuerpo técnico sin nombramiento.")]
    StaffRole? Role,
    [property: Description("Desde cuándo vale su nombramiento.")]
    DateOnly? ValidFrom,
    [property: Description("Hasta cuándo vale su nombramiento (como mucho, el final de la temporada).")]
    DateOnly? ValidUntil);

public sealed record CoachClubCoverDto(
    Guid ClubId,
    string ClubName,
    LicenseStatus Status,
    [property: Description("Último día con acceso por esta licencia si no se renueva.")]
    DateOnly ValidUntil,
    [property: Description("Días que quedan de acceso; 0 si ha caducado.")]
    int DaysLeft,
    [property: Description("true si la licencia del club se renueva sola: el acceso sigue después de ValidUntil.")]
    bool Renews,
    [property: Description("Sus equipos de este club, con su nombramiento.")]
    IReadOnlyList<CoachSeatDto> Teams,
    [property: Description("Espacio de vídeo del club: lo comparten todos sus equipos y es el que gastan los vídeos que sube.")]
    ClubStorageDto Storage,
    [property: Description("Lo que ocupan sus equipos del espacio del club (vídeos, jugadas recortadas de ellos que cubre el club y subidas en curso), en bytes.")]
    long TeamsUsedBytes);

public sealed record CoachSubscriptionDto(
    [property: Description("Los clubes cuya licencia le cubre, con solo lo que le toca a él: sus equipos, su nombramiento, hasta cuándo y el espacio de vídeo. Nada de lo que paga el club.")]
    IReadOnlyList<CoachClubCoverDto> Clubs,
    [property: Description("Su licencia individual: la que tiene o, si no le cubre ningún club, la prueba que estrena. null si le cubre su club y nunca la ha tenido.")]
    IndividualLicenseDto? Individual,
    [property: Description("Sus jugadas destacadas: cuántas tiene y cuántas puede tener.")]
    HighlightQuotaDto Highlights);

public sealed record MySubscriptionDto(
    [property: Description("Club o Coach: qué parte viene rellena.")]
    LicenseHolder Holder,
    [property: Description("Precios y cupos de las licencias (los mismos que la página pública de precios).")]
    LicensingCatalogDto Catalog,
    [property: Description("Solo el club: su licencia, quién ocupa cada licencia de técnico y las jugadas destacadas que cubre.")]
    ClubSubscriptionDto? Club,
    [property: Description("Solo el técnico: lo que le cubre a él.")]
    CoachSubscriptionDto? Coach);

// «Mi suscripción» (Diego, 09-12-2026): todo lo que conlleva la licencia, siempre a mano desde el menú de la cuenta. El club
// ve su licencia entera; el técnico, solo lo que le toca de la licencia de su club (sus equipos, su nombramiento, hasta
// cuándo y el espacio de vídeo) y su licencia individual, nunca lo que paga el club ni el resto de su cuerpo técnico.
public sealed record GetMySubscriptionQuery : IQuery<MySubscriptionDto>;

internal sealed class GetMySubscriptionHandler(
    ICurrentUser currentUser,
    LicenseAccounts accounts,
    LicenseDescriber describer,
    ILicenseGate gate,
    ILicenseStore licenses,
    IClubStore clubs,
    ICoachStore coaches,
    ICoachAppointmentStore appointments,
    ISquadStore squads,
    ITeamStore teams,
    IHighlightStore highlights,
    HighlightAllowances allowances,
    ClubVideoSpace videoSpace,
    TimeProvider clock) : IQueryHandler<GetMySubscriptionQuery, MySubscriptionDto>
{
    public async Task<MySubscriptionDto> Handle(GetMySubscriptionQuery query, CancellationToken cancellationToken)
    {
        if (!currentUser.IsAuthenticated) throw new UnauthenticatedException();
        if (currentUser.ClubId is null && currentUser.CoachId is null)
            throw new ForbiddenException(ErrorCode.LicenseSubscriptionClubOrCoach);

        var catalog = await describer.CatalogAsync(cancellationToken);
        return currentUser.CoachId is { } coachId
            ? new MySubscriptionDto(LicenseHolder.Coach, catalog, null, await CoachAsync(coachId, cancellationToken))
            : new MySubscriptionDto(LicenseHolder.Club, catalog, await ClubAsync(catalog, cancellationToken), null);
    }

    private async Task<ClubSubscriptionDto> ClubAsync(LicensingCatalogDto catalog, CancellationToken cancellationToken)
    {
        var (club, license) = await accounts.CurrentClubAsync(cancellationToken);
        var (dto, seats) = await describer.DescribeWithSeatsAsync(license, cancellationToken);

        // Quien ya canjeó su nombramiento sale con el nombre de su cuenta, como en su perfil.
        var redeemed = seats.Select(s => s.CoachId).OfType<Guid>().Distinct().ToList();
        var names = redeemed.Count == 0
            ? new Dictionary<Guid, string>()
            : (await coaches.GetByIdsAsync(redeemed, cancellationToken)).ToDictionary(c => c.Id, c => c.DisplayName);
        var order = dto.Teams.Select((team, index) => (team, index)).ToDictionary(x => x.team.TeamId, x => (x.index, x.team.TeamName));
        var today = SquadAccess.Today(clock);

        var seatDtos = seats
            .OrderBy(s => order.TryGetValue(s.TeamId, out var team) ? team.index : int.MaxValue)
            .ThenBy(s => s.Role)
            .Select(s => new SubscriptionSeatDto(
                s.Id, s.TeamId, order.TryGetValue(s.TeamId, out var team) ? team.TeamName : "Equipo",
                s.CoachId is { } id && names.TryGetValue(id, out var name) ? name : s.CoachName,
                s.CoachId, s.Role, s.StatusOn(today), s.ValidFrom, s.ValidUntil))
            .ToList();

        var covered = await highlights.CountCoveredByClubAsync(club.Id, cancellationToken);
        var highlightsDto = new SubscriptionHighlightsDto(catalog.HighlightsPerPlayer, catalog.HighlightsPerAccount, covered.Players, covered.Staff);
        return new ClubSubscriptionDto(dto, seatDtos, highlightsDto);
    }

    private async Task<CoachSubscriptionDto> CoachAsync(Guid coachId, CancellationToken cancellationToken)
    {
        var today = SquadAccess.Today(clock);
        var own = await squads.GetRefsByCoachAsync(coachId, today, cancellationToken);
        var appointed = (await appointments.GetByCoachAsync(coachId, cancellationToken))
            .Where(a => a.StatusOn(today) == AppointmentStatus.Active)
            .ToList();
        var teamMap = own.Count == 0
            ? new Dictionary<Guid, Team>()
            : (await teams.GetByIdsAsync(own.Select(s => s.TeamId).Distinct().ToList(), cancellationToken)).ToDictionary(t => t.Id);

        // Sus plantillas, juntas por el club del equipo: una licencia por club, con solo sus equipos.
        var byClub = new Dictionary<Guid, (Club Club, List<SquadRef> Squads)>();
        foreach (var squad in own)
        {
            if (await clubs.GetByTeamAsync(squad.TeamId, cancellationToken) is not { } owner) continue;
            if (!byClub.TryGetValue(owner.Id, out var entry)) byClub[owner.Id] = entry = (owner, []);
            entry.Squads.Add(squad);
        }

        var covers = new List<CoachClubCoverDto>();
        foreach (var (club, clubSquads) in byClub.Values)
        {
            var license = await gate.EnsureForClubAsync(club, cancellationToken);
            var seats = clubSquads
                .Select(squad =>
                {
                    var appointment = appointed.FirstOrDefault(a => a.TeamId == squad.TeamId && a.SeasonId == squad.SeasonId);
                    var team = teamMap.GetValueOrDefault(squad.TeamId);
                    return new CoachSeatDto(squad.TeamId, team?.Name ?? "Equipo", team?.CrestLink(), squad.Id,
                        appointment?.Role, appointment?.ValidFrom, appointment?.ValidUntil);
                })
                .ToList();
            var storage = await videoSpace.DescribeAsync(club, license, cancellationToken);
            var teamsUsed = await videoSpace.UsedBytesAsync(clubSquads.Select(s => s.TeamId).Distinct().ToList(), cancellationToken);
            covers.Add(new CoachClubCoverDto(
                club.Id, club.Name, license.StatusOn(today), license.ValidUntil,
                Math.Max(0, license.ValidUntil.DayNumber - today.DayNumber + 1),
                license.IsRenewing && license.IsActiveOn(today), seats, storage, teamsUsed));
        }

        var coveredByClub = await accounts.CoveredByClubAsync(cancellationToken);
        var quota = await allowances.ForAsync(HighlightOwners.Current(currentUser), null, cancellationToken);
        return new CoachSubscriptionDto(covers, await IndividualAsync(coachId, coveredByClub, cancellationToken), quota.ToDto());
    }

    // Como en el estado de la licencia: la individual sale si ya existe o si hace falta (no le cubre ningún club, y entonces
    // estrena su prueba); a quien le cubre su club y nunca la ha tenido no se le crea.
    private async Task<IndividualLicenseDto?> IndividualAsync(Guid coachId, bool coveredByClub, CancellationToken cancellationToken)
    {
        var license = coveredByClub
            ? await licenses.GetByCoachAsync(coachId, cancellationToken)
            : await gate.EnsureIndividualAsync(LicenseHolder.Coach, coachId, cancellationToken);
        return license is null ? null : await describer.DescribeIndividualAsync(license, coveredByClub, cancellationToken);
    }
}
