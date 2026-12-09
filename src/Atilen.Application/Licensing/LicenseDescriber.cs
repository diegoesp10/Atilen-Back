using Atilen.Application.Common;
using Atilen.Application.Teams;
using Atilen.Application.Videos;
using Atilen.Domain.Clubs;
using Atilen.Domain.Coaches;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Competitions;
using Atilen.Domain.Licensing;
using Atilen.Domain.Players;
using Atilen.Domain.Squads;
using Atilen.Domain.Teams;
using FluentValidation;
using Microsoft.Extensions.Options;

namespace Atilen.Application.Licensing;

// Cuenta el cuerpo técnico de los equipos del club y monta la vista de la licencia (renovación, técnicos contratados y
// en uso, equipos que cubre), o la de la licencia individual de un jugador o un entrenador.
internal sealed class LicenseDescriber(
    IClubStore clubs,
    IPlayerStore players,
    ICoachStore coaches,
    ITeamStore teams,
    ISquadStore squads,
    ICompetitionStore competitions,
    ICoachAppointmentStore appointments,
    ILicensingCatalog catalog,
    ClubVideoSpace videoSpace,
    IOptions<LicensingOptions> options,
    TimeProvider clock)
{
    public async Task<LicensingCatalogDto> CatalogAsync(CancellationToken cancellationToken)
    {
        var o = await catalog.GetAsync(cancellationToken);
        return new(Price(o, LicenseItem.Club), Price(o, LicenseItem.StaffSeat), o.Currency, o.TrialDays, o.TrialStaffSeats, o.MaxStaffSeats,
            AccountLicense.RenewalGraceDays, options.Value.Provider, Price(o, LicenseItem.IndividualPlayer), Price(o, LicenseItem.IndividualCoach),
            Price(o, LicenseItem.StoragePack), o.IncludedStorageGb, o.StoragePackGb, o.MaxStoragePacks, o.HighlightsPerPlayer, o.HighlightsPerAccount,
            Price(o, LicenseItem.Team), AccountLicense.IncludedTeams);
    }

    private static LicensePriceDto Price(LicensingSettings settings, LicenseItem item) =>
        new(settings.For(item).MonthlyPriceCents, settings.For(item).YearlyPriceCents);

    // Nombre del dueño: el club, o el jugador o el entrenador de la licencia individual.
    public async Task<string> HolderNameAsync(AccountLicense license, CancellationToken cancellationToken) => license.Holder switch
    {
        LicenseHolder.Player => (await players.GetByIdAsync(license.HolderId, cancellationToken))?.DisplayName ?? "Jugador",
        LicenseHolder.Coach => (await coaches.GetByIdAsync(license.HolderId, cancellationToken))?.DisplayName ?? "Entrenador",
        _ => (await clubs.GetByIdAsync(license.HolderId, cancellationToken))?.Name ?? "Club",
    };

    // Nombramientos de la temporada en curso que ocupan plaza: vigentes o pendientes de canjear.
    public async Task<int> StaffCountAsync(Guid teamId, CancellationToken cancellationToken) =>
        (await StaffCountsAsync([teamId], cancellationToken)).GetValueOrDefault(teamId);

    // Las licencias de técnico son una bolsa del club: cuentan los técnicos de todos sus equipos.
    public async Task<int> ClubStaffCountAsync(Club club, CancellationToken cancellationToken) =>
        (await StaffCountsAsync(club.Teams.Select(t => t.TeamId), cancellationToken)).Values.Sum();

    // La temporada en curso de cada equipo y los nombramientos que ocupan plaza en ella (vigentes o pendientes de
    // canjear), para todos los equipos a la vez.
    private async Task<(IReadOnlyDictionary<Guid, Season> Seasons, IReadOnlyList<CoachAppointment> Seats)> SeasonsAndSeatsAsync(
        IEnumerable<Guid> teamIds, CancellationToken cancellationToken)
    {
        var seasons = (await competitions.GetByTeamsAsync(teamIds, cancellationToken: cancellationToken))
            .Where(pair => pair.Value.CurrentSeason is not null)
            .ToDictionary(pair => pair.Key, pair => pair.Value.CurrentSeason!);
        var today = SquadAccess.Today(clock);
        IReadOnlyList<CoachAppointment> seats = seasons.Count == 0
            ? []
            : (await appointments.GetByTeamsAndSeasonsAsync(seasons.Keys, seasons.Values.Select(s => s.Id), cancellationToken))
                .Where(a => seasons.TryGetValue(a.TeamId, out var season) && season.Id == a.SeasonId)
                .Where(a => a.StatusOn(today) is AppointmentStatus.Pending or AppointmentStatus.Active)
                .ToList();
        return (seasons, seats);
    }

    private static Dictionary<Guid, int> CountByTeam(IEnumerable<CoachAppointment> seats) =>
        seats.GroupBy(a => a.TeamId).ToDictionary(g => g.Key, g => g.Count());

    private async Task<Dictionary<Guid, int>> StaffCountsAsync(IEnumerable<Guid> teamIds, CancellationToken cancellationToken) =>
        CountByTeam((await SeasonsAndSeatsAsync(teamIds, cancellationToken)).Seats);

    // Los técnicos de la licencia deben cubrir los nombramientos que ya tiene el club.
    public async Task EnsureStaffFitsAsync(Club club, int staffSeats, CancellationToken cancellationToken)
    {
        var inUse = await ClubStaffCountAsync(club, cancellationToken);
        if (inUse > staffSeats)
            throw new ConflictException(ErrorCode.LicenseStaffSeatsTooFew, LicenseTexts.Staff(inUse), LicenseTexts.Staff(staffSeats));
    }

    // onlyTeams: para un técnico o un jugador, sus equipos (no se le enseña el cuerpo técnico del resto del club).
    public async Task<ClubLicenseDto> DescribeAsync(AccountLicense license, CancellationToken cancellationToken, IReadOnlySet<Guid>? onlyTeams = null) =>
        (await DescribeWithSeatsAsync(license, cancellationToken, onlyTeams)).License;

    // La licencia y quién ocupa cada una de sus plazas de técnico (los nombramientos que cuenta StaffInUse), con las
    // mismas consultas.
    public async Task<(ClubLicenseDto License, IReadOnlyList<CoachAppointment> Seats)> DescribeWithSeatsAsync(
        AccountLicense license, CancellationToken cancellationToken, IReadOnlySet<Guid>? onlyTeams = null)
    {
        var today = SquadAccess.Today(clock);
        var o = await catalog.GetAsync(cancellationToken);
        var club = await clubs.GetByIdAsync(license.HolderId, cancellationToken);

        // Equipos, temporadas, plantillas y nombramientos de todos los equipos cubiertos en unas pocas consultas.
        var wanted = (club?.Teams.OrderBy(t => t.AddedAt) ?? Enumerable.Empty<ClubTeam>())
            .Where(t => onlyTeams is null || onlyTeams.Contains(t.TeamId))
            .Select(t => t.TeamId)
            .ToList();
        var teamMap = (await teams.GetByIdsAsync(wanted, cancellationToken)).ToDictionary(t => t.Id);
        var found = wanted.Where(teamMap.ContainsKey).ToList();
        var (seasons, seats) = await SeasonsAndSeatsAsync(found, cancellationToken);
        var staff = CountByTeam(seats);
        var squadByTeam = seasons.Count == 0
            ? new Dictionary<Guid, Guid>()
            : (await squads.GetRefsAsync(seasons.Keys, seasons.Values.Select(s => s.Id), cancellationToken))
                .Where(s => seasons.TryGetValue(s.TeamId, out var season) && season.Id == s.SeasonId)
                .GroupBy(s => s.TeamId)
                .ToDictionary(g => g.Key, g => g.First().Id);

        var covered = found
            .Select(id => teamMap[id])
            .Select(team => new LicensedTeamDto(
                team.Id, team.Name, team.CrestLink(),
                squadByTeam.TryGetValue(team.Id, out var squadId) ? squadId : null,
                staff.GetValueOrDefault(team.Id)))
            .ToList();

        // El espacio de los mismos equipos: a un técnico o a un jugador no se le enseña el del resto del club.
        var storage = ClubVideoSpace.Summary(
            license, o, club?.Teams.Where(t => teamMap.ContainsKey(t.TeamId)) ?? [], teamMap, await videoSpace.UsedBytesByTeamAsync(found, cancellationToken));
        var dto = new ClubLicenseDto(
            license.HolderId, club?.Name ?? "Club", license.StatusOn(today),
            license.TrialEndsOn, license.PaidUntil, license.ValidUntil,
            Math.Max(0, license.ValidUntil.DayNumber - today.DayNumber + 1),
            license.IsContracted, license.Interval, license.AutoRenew, license.NextInterval,
            license.StaffSeats, license.NextStaffSeats, license.StaffLimit(o.TrialStaffSeats), covered.Sum(t => t.StaffCount),
            license.Teams, license.NextTeams, license.RenewsOn, RenewalPrice(license, o), covered, storage);
        return (dto, seats);
    }

    public async Task<IndividualLicenseDto> DescribeIndividualAsync(AccountLicense license, bool coveredByClub, CancellationToken cancellationToken)
    {
        var today = SquadAccess.Today(clock);
        var o = await catalog.GetAsync(cancellationToken);
        return new IndividualLicenseDto(
            license.Id, license.Holder, await HolderNameAsync(license, cancellationToken), license.StatusOn(today),
            license.TrialEndsOn, license.PaidUntil, license.ValidUntil,
            Math.Max(0, license.ValidUntil.DayNumber - today.DayNumber + 1),
            license.IsContracted, license.Interval, license.AutoRenew, license.NextInterval,
            license.RenewsOn, RenewalPrice(license, o), Price(o, license.Item), coveredByClub);
    }

    private static int? RenewalPrice(AccountLicense license, LicensingSettings settings) =>
        license.IsRenewing
            ? settings.SubscriptionPriceCents(license.Item, license.NextInterval ?? license.Interval!.Value, license.RenewalAddOns)
            : null;

    public async Task<LicenseCheckoutDto> DescribeAsync(LicensePayment payment, AccountLicense license, string url, CancellationToken cancellationToken)
    {
        var teamNames = new List<string>();
        if (license.Holder == LicenseHolder.Club && await clubs.GetByIdAsync(license.HolderId, cancellationToken) is { } club)
        {
            var ordered = club.Teams.OrderBy(t => t.AddedAt).Select(t => t.TeamId).ToList();
            var teamMap = (await teams.GetByIdsAsync(ordered, cancellationToken)).ToDictionary(t => t.Id);
            teamNames = ordered.Where(teamMap.ContainsKey).Select(id => teamMap[id].Name).ToList();
        }

        // Sin cobro hoy, el primero llega al acabar lo que ya cubría la licencia (una vez dada de alta, su renovación).
        var firstCharge = DateOnly.FromDateTime(payment.CreatedAt.UtcDateTime);
        if (payment.AmountCents == 0)
            firstCharge = license.RenewsOn ?? license.ValidUntil.AddDays(1);
        return new LicenseCheckoutDto(
            payment.SessionId, url, license.Holder, await HolderNameAsync(license, cancellationToken), teamNames, payment.Interval,
            payment.StaffSeats, payment.AmountCents, payment.PeriodPriceCents, firstCharge, payment.Currency, payment.Provider, payment.Status,
            StoragePacks: payment.StoragePacks, Teams: payment.Teams);
    }
}
