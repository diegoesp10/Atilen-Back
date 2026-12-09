using System.Reflection;
using System.Text.Json;
using Microsoft.Extensions.Options;
using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Common;
using Atilen.Application.Highlights;
using Atilen.Application.Licensing;
using Atilen.Application.Videos;
using Atilen.Domain.Clubs;
using Atilen.Domain.Coaches;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Competitions;
using Atilen.Domain.Highlights;
using Atilen.Domain.Licensing;
using Atilen.Domain.Players;
using Atilen.Domain.Squads;
using Atilen.Domain.Teams;
using Atilen.Domain.Videos;

namespace Atilen.Application.Tests;

// «Mi suscripción» (Diego, 09-12-2026): el club ve todo lo que conlleva su licencia (equipos, técnicos, espacio y jugadas);
// el técnico, solo lo que le toca a él de la licencia de su club, y su licencia individual.
public class MySubscriptionTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 9, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = DateOnly.FromDateTime(Now.UtcDateTime);
    private static readonly DateOnly SeasonStart = new(2026, 8, 1);
    private static readonly DateOnly SeasonEnd = new(2027, 6, 30);

    [Fact]
    public async Task The_club_sees_its_license_who_holds_each_staff_seat_and_the_highlights_it_covers()
    {
        var world = new World();
        world.Appoint(world.Filial, "Nel Ayudante", StaffRole.AssistantCoach);
        world.Appoint(world.FirstTeam, "Abel", StaffRole.HeadCoach, redeemedBy: world.Coach);
        world.Appoint(world.FirstTeam, "Revocado", StaffRole.Physio).Revoke(Now);
        world.Appointments.Add(CoachAppointment.Create(
            world.Club.Id, world.FirstTeam.Id, Guid.NewGuid(), "De otra temporada", null, StaffRole.Delegate, SeasonStart, SeasonEnd, Now));
        world.Covered = new HighlightClubCover(Players: 7, Staff: 3);

        var result = await world.Handler(world.ClubUser).Handle(new GetMySubscriptionQuery(), default);

        Assert.Equal(LicenseHolder.Club, result.Holder);
        Assert.Null(result.Coach);
        var club = Assert.IsType<ClubSubscriptionDto>(result.Club);
        Assert.Equal(2, club.License.StaffInUse);
        Assert.Equal([world.FirstTeam.Id, world.Filial.Id], club.License.Teams.Select(t => t.TeamId));
        // Del primer equipo a los filiales; quien ya canjeó el nombramiento, con el nombre de su cuenta.
        Assert.Collection(club.Seats,
            seat => Assert.Equal(("CD Vallobín", "Abel Pablo", world.Coach.Id, StaffRole.HeadCoach, AppointmentStatus.Active),
                (seat.TeamName, seat.CoachName, seat.CoachId, seat.Role, seat.Status)),
            seat => Assert.Equal(("CD Vallobín B", "Nel Ayudante", (Guid?)null, StaffRole.AssistantCoach, AppointmentStatus.Pending),
                (seat.TeamName, seat.CoachName, seat.CoachId, seat.Role, seat.Status)));
        Assert.Equal(new SubscriptionHighlightsDto(LicensingSettings.DefaultHighlightsPerPlayer, LicensingSettings.DefaultHighlightsPerAccount, 7, 3),
            club.Highlights);
    }

    [Fact]
    public async Task The_coach_only_sees_what_concerns_him_of_his_club_license()
    {
        var world = new World();
        world.License.Subscribe(BillingInterval.Yearly, new LicenseAddOns(3, 0, 0), "mock", "sub_1", "cus_1", Now);
        world.Appoint(world.FirstTeam, "Abel", StaffRole.HeadCoach, redeemedBy: world.Coach);
        world.Appoint(world.Filial, "Otro Técnico", StaffRole.HeadCoach);
        world.CoachSquads.Add(world.SquadOf(world.FirstTeam));
        world.Stored[world.FirstTeam.Id] = StorageUnits.Gb(12);
        world.Stored[world.Filial.Id] = StorageUnits.Gb(5);
        world.Saved = 4;

        var result = await world.Handler(world.CoachUser).Handle(new GetMySubscriptionQuery(), default);

        Assert.Equal(LicenseHolder.Coach, result.Holder);
        Assert.Null(result.Club);
        var coach = Assert.IsType<CoachSubscriptionDto>(result.Coach);
        var cover = Assert.Single(coach.Clubs);
        Assert.Equal(("CD Vallobín", LicenseStatus.Trial, true), (cover.ClubName, cover.Status, cover.Renews));
        var team = Assert.Single(cover.Teams);
        Assert.Equal((world.FirstTeam.Id, (StaffRole?)StaffRole.HeadCoach, (DateOnly?)SeasonEnd), (team.TeamId, team.Role, team.ValidUntil));
        // Solo el espacio de su equipo: cada equipo tiene el suyo.
        var space = Assert.Single(cover.Storage);
        Assert.Equal((world.FirstTeam.Id, StorageUnits.Gb(12), StorageUnits.Gb(50)), (space.TeamId, space.UsedBytes, space.LimitBytes));
        Assert.Null(coach.Individual);
        Assert.Equal((4, LicensingSettings.DefaultHighlightsPerAccount, true), (coach.Highlights.Saved, coach.Highlights.Max, coach.Highlights.CanSave));

        // Nada de lo que paga el club ni del resto de su cuerpo técnico.
        var json = JsonSerializer.Serialize(coach, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.DoesNotContain("price", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("staffSeats", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Otro Técnico", json);
        Assert.DoesNotContain(world.Filial.Id.ToString(), json);
    }

    [Fact]
    public async Task A_coach_without_a_club_sees_his_individual_license_and_starts_its_trial()
    {
        var world = new World { CoveredByClub = false };

        var result = await world.Handler(world.CoachUser).Handle(new GetMySubscriptionQuery(), default);

        var coach = Assert.IsType<CoachSubscriptionDto>(result.Coach);
        Assert.Empty(coach.Clubs);
        var individual = Assert.IsType<IndividualLicenseDto>(coach.Individual);
        Assert.Equal((LicenseHolder.Coach, LicenseStatus.Trial, false, "Abel Pablo"),
            (individual.Holder, individual.Status, individual.CoveredByClub, individual.HolderName));
        Assert.NotNull(world.OwnLicense);
    }

    [Fact]
    public async Task Players_have_no_subscription_page()
    {
        var world = new World();

        var error = await Assert.ThrowsAsync<ForbiddenException>(() =>
            world.Handler(new User(Guid.NewGuid(), PlayerId: Guid.NewGuid())).Handle(new GetMySubscriptionQuery(), default));

        Assert.Equal(ErrorCode.LicenseSubscriptionClubOrCoach, error.Code);
    }

    private sealed class World
    {
        public Club Club { get; } = Club.Register(Guid.NewGuid(), "CD Vallobín", Now.AddMonths(-1));
        public Team FirstTeam { get; } = Team.Create("CD Vallobín", "VAL", null);
        public Team Filial { get; } = Team.Create("CD Vallobín B", "VAL B", null);
        public Coach Coach { get; } = Coach.Register(Guid.NewGuid(), "Abel Pablo", Now.AddMonths(-1));
        public AccountLicense License { get; }
        public AccountLicense? OwnLicense { get; private set; }
        public Dictionary<Guid, Competition> Competitions { get; } = [];
        public List<CoachAppointment> Appointments { get; } = [];
        public List<SquadRef> CoachSquads { get; } = [];
        public Dictionary<Guid, long> Stored { get; } = [];
        public HighlightClubCover Covered { get; set; }
        public int Saved { get; set; }
        public bool CoveredByClub { get; init; } = true;

        public User ClubUser => new(Club.UserId, ClubId: Club.Id);
        public User CoachUser => new(Coach.UserId, CoachId: Coach.Id);

        private readonly Dictionary<Guid, Guid> _squads = [];

        public World()
        {
            Club.AddTeam(FirstTeam.Id, Now.AddMonths(-1));
            Club.AddTeam(Filial.Id, Now.AddDays(-20));
            License = AccountLicense.StartForClub(Club.Id, Today, 30, Now);
            foreach (var team in new[] { FirstTeam, Filial })
            {
                var competition = Competition.Create("Liga", team == FirstTeam ? "Primera" : "Segunda", CompetitionLevel.Regional, 1, null, "Asturias", null);
                competition.MarkCurrent(competition.AddSeason("2026/2027", SeasonStart, SeasonEnd, null).Id);
                Competitions[team.Id] = competition;
                _squads[team.Id] = Guid.NewGuid();
            }
        }

        public CoachAppointment Appoint(Team team, string name, StaffRole role, Coach? redeemedBy = null)
        {
            var appointment = CoachAppointment.Create(
                Club.Id, team.Id, Competitions[team.Id].CurrentSeason!.Id, name, null, role, SeasonStart, SeasonEnd, Now.AddDays(-30));
            if (redeemedBy is not null) appointment.Redeem(redeemedBy.Id, Now.AddDays(-29));
            Appointments.Add(appointment);
            return appointment;
        }

        public SquadRef SquadOf(Team team) =>
            new(_squads[team.Id], team.Id, Competitions[team.Id].CurrentSeason!.Id, SquadVisibility.Private);

        public GetMySubscriptionHandler Handler(ICurrentUser user)
        {
            var clock = new FixedClock(Now);
            var catalog = Stub<ILicensingCatalog>((method, _) => method == nameof(ILicensingCatalog.GetAsync)
                ? Task.FromResult(LicensingSettings.CreateDefault(Now))
                : throw new NotSupportedException(method));
            var space = new ClubVideoSpace(Videos, Uploads, Clips, Teams, catalog, clock);
            var describer = new LicenseDescriber(Clubs, Players, Coaches, Teams, Squads, CompetitionStore, AppointmentStore, catalog, space,
                Options.Create(new LicensingOptions()), clock);
            return new GetMySubscriptionHandler(user, new LicenseAccounts(user, Gate, Clubs, Licenses), describer, Gate, Licenses, Clubs,
                Coaches, AppointmentStore, Squads, Teams, Highlights, new HighlightAllowances(Highlights, Licenses, catalog, clock), space, clock);
        }

        private IEnumerable<Team> AllTeams => [FirstTeam, Filial];

        private IClubStore Clubs => Stub<IClubStore>((method, args) => method switch
        {
            nameof(IClubStore.GetByIdAsync) => Task.FromResult((Guid)args![0]! == Club.Id ? Club : null),
            nameof(IClubStore.GetByUserIdAsync) => Task.FromResult((Guid)args![0]! == Club.UserId ? Club : null),
            nameof(IClubStore.GetByTeamAsync) => Task.FromResult(Club.Manages((Guid)args![0]!) ? Club : null),
            _ => throw new NotSupportedException(method),
        });

        private ITeamStore Teams => Stub<ITeamStore>((method, args) => method switch
        {
            nameof(ITeamStore.GetByIdsAsync) => Task.FromResult<IReadOnlyList<Team>>(
                AllTeams.Where(t => ((IEnumerable<Guid>)args![0]!).Contains(t.Id)).ToList()),
            _ => throw new NotSupportedException(method),
        });

        private ICompetitionStore CompetitionStore => Stub<ICompetitionStore>((method, args) => method switch
        {
            nameof(ICompetitionStore.GetByTeamsAsync) => Task.FromResult<IReadOnlyDictionary<Guid, Competition>>(
                Competitions.Where(pair => ((IEnumerable<Guid>)args![0]!).Contains(pair.Key)).ToDictionary()),
            _ => throw new NotSupportedException(method),
        });

        private ICoachAppointmentStore AppointmentStore => Stub<ICoachAppointmentStore>((method, args) => method switch
        {
            nameof(ICoachAppointmentStore.GetByTeamsAndSeasonsAsync) => Task.FromResult<IReadOnlyList<CoachAppointment>>(
                Appointments.Where(a => ((IEnumerable<Guid>)args![0]!).Contains(a.TeamId)).ToList()),
            nameof(ICoachAppointmentStore.GetByCoachAsync) => Task.FromResult<IReadOnlyList<CoachAppointment>>(
                Appointments.Where(a => a.CoachId == (Guid)args![0]!).ToList()),
            _ => throw new NotSupportedException(method),
        });

        private ISquadStore Squads => Stub<ISquadStore>((method, args) => method switch
        {
            nameof(ISquadStore.GetRefsAsync) => Task.FromResult<IReadOnlyList<SquadRef>>(
                AllTeams.Where(t => ((IEnumerable<Guid>)args![0]!).Contains(t.Id)).Select(SquadOf).ToList()),
            nameof(ISquadStore.GetRefsByCoachAsync) => Task.FromResult<IReadOnlyList<SquadRef>>(
                (Guid)args![0]! == Coach.Id ? CoachSquads : []),
            _ => throw new NotSupportedException(method),
        });

        private ICoachStore Coaches => Stub<ICoachStore>((method, args) => method switch
        {
            nameof(ICoachStore.GetByIdAsync) => Task.FromResult((Guid)args![0]! == Coach.Id ? Coach : null),
            nameof(ICoachStore.GetByIdsAsync) => Task.FromResult<IReadOnlyList<Coach>>(
                ((IEnumerable<Guid>)args![0]!).Contains(Coach.Id) ? [Coach] : []),
            _ => throw new NotSupportedException(method),
        });

        private static IPlayerStore Players => Stub<IPlayerStore>((method, _) => throw new NotSupportedException(method));

        private ILicenseStore Licenses => Stub<ILicenseStore>((method, args) => method switch
        {
            nameof(ILicenseStore.GetByCoachAsync) => Task.FromResult((Guid)args![0]! == Coach.Id ? OwnLicense : null),
            nameof(ILicenseStore.GetByPlayersAsync) => Task.FromResult<IReadOnlyList<AccountLicense>>([]),
            _ => throw new NotSupportedException(method),
        });

        private ILicenseGate Gate => Stub<ILicenseGate>((method, args) => method switch
        {
            nameof(ILicenseGate.EnsureForClubAsync) => Task.FromResult(License),
            nameof(ILicenseGate.IsViewerLicensedAsync) => Task.FromResult(CoveredByClub),
            nameof(ILicenseGate.EnsureIndividualAsync) => Task.FromResult(OwnLicense ??= AccountLicense.StartForCoach((Guid)args![1]!, Today, 30, Now)),
            _ => throw new NotSupportedException(method),
        });

        private IHighlightStore Highlights => Stub<IHighlightStore>((method, args) => method switch
        {
            nameof(IHighlightStore.CountCoveredByClubAsync) => Task.FromResult(Covered),
            nameof(IHighlightStore.CountAsync) => Task.FromResult<IReadOnlyDictionary<Guid, HighlightCount>>(
                ((IReadOnlyCollection<Guid>)args![0]!).ToDictionary(id => id, _ => new HighlightCount(Saved, 0))),
            _ => throw new NotSupportedException(method),
        });

        private IMatchVideoStore Videos => Stub<IMatchVideoStore>((method, args) => method switch
        {
            nameof(IMatchVideoStore.SizeByTeamAsync) => Task.FromResult<IReadOnlyDictionary<Guid, long>>(
                Stored.Where(pair => ((IReadOnlyCollection<Guid>)args![0]!).Contains(pair.Key)).ToDictionary()),
            _ => throw new NotSupportedException(method),
        });

        private static IVideoUploadStore Uploads => Stub<IVideoUploadStore>((method, _) => method == nameof(IVideoUploadStore.GetOpenByTeamsAsync)
            ? Task.FromResult<IReadOnlyList<OpenVideoUpload>>([])
            : throw new NotSupportedException(method));

        private static IHighlightClipStore Clips => Stub<IHighlightClipStore>((method, _) => method == nameof(IHighlightClipStore.SizeByTeamAsync)
            ? Task.FromResult<IReadOnlyDictionary<Guid, long>>(new Dictionary<Guid, long>())
            : throw new NotSupportedException(method));
    }

    private sealed record User(Guid? UserId, Guid? ClubId = null, Guid? CoachId = null, Guid? PlayerId = null) : ICurrentUser
    {
        public bool IsAuthenticated => true;

        public AccountType? AccountType =>
            ClubId is not null ? Abstractions.Identity.AccountType.Club
            : CoachId is not null ? Abstractions.Identity.AccountType.Coach
            : Abstractions.Identity.AccountType.Player;
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private static T Stub<T>(Func<string, object?[]?, object?> call) where T : class
    {
        var stub = DispatchProxy.Create<T, ClubAsStaffTests.StoreProxy>();
        ((ClubAsStaffTests.StoreProxy)(object)stub).Call = call;
        return stub;
    }
}
