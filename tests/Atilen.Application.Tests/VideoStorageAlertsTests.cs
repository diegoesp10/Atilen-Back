using System.Reflection;
using Atilen.Application.Licensing;
using Atilen.Application.Videos;
using Atilen.Domain.Alerts;
using Atilen.Domain.Clubs;
using Atilen.Domain.Licensing;
using Atilen.Domain.Teams;
using Atilen.Domain.Videos;

namespace Atilen.Application.Tests;

// Avisos del espacio de vídeo de cada equipo en la campanita del club: al pasar del 80 % y del 95 %, y cuando un vídeo no
// cabe; se resuelven al bajar de nivel o al cambiar el espacio del equipo, y el mismo no vuelve en una semana.
public class VideoStorageAlertsTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 3, 10, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(39_990_000_000, 0)]
    [InlineData(40_000_000_000, 80)]
    [InlineData(47_499_999_999, 80)]
    [InlineData(47_500_000_000, 95)]
    [InlineData(50_000_000_000, 95)]
    public void The_level_is_the_highest_share_reached(long used, int level) =>
        Assert.Equal(level, VideoStorageAlerts.Level(used, StorageUnits.Gb(50)));

    [Fact]
    public async Task Passing_80_and_then_95_percent_leaves_only_the_alert_of_the_current_level()
    {
        var world = new World();
        world.Stored = StorageUnits.Gb(39);
        await world.SyncAsync();
        Assert.Empty(world.Alerts);

        world.Stored = StorageUnits.Gb(41);
        await world.SyncAsync();
        var low = Assert.Single(world.Alerts);
        Assert.Equal((AlertKind.VideoStorageLow, "Queda poco espacio de vídeo en CD Vallobín", $"/club/espacio?equipo={world.Team.Id}", false),
            (low.Kind, low.Title, low.Link, low.IsResolved));
        Assert.Contains("41 GB de 50 GB (82 %)", low.Message);
        Assert.Contains("quedan 9 GB libres", low.Message);

        world.Stored = StorageUnits.Gb(48);
        await world.SyncAsync();
        Assert.True(low.IsResolved);
        var almost = Assert.Single(world.Alerts, a => !a.IsResolved);
        Assert.Equal("El espacio de vídeo de CD Vallobín está casi lleno", almost.Title);

        await world.SyncAsync();
        Assert.Equal(2, world.Alerts.Count);
    }

    [Fact]
    public async Task Freeing_space_resolves_it_and_the_same_alert_waits_a_week_before_coming_back()
    {
        var world = new World();
        world.Stored = StorageUnits.Gb(42);
        await world.SyncAsync();

        world.Stored = StorageUnits.Gb(30);
        await world.SyncAsync();
        Assert.All(world.Alerts, a => Assert.True(a.IsResolved));

        world.Clock.Advance(TimeSpan.FromDays(2));
        world.Stored = StorageUnits.Gb(42);
        await world.SyncAsync();
        Assert.Single(world.Alerts);

        world.Clock.Advance(TimeSpan.FromDays(6));
        await world.SyncAsync();
        Assert.Equal(2, world.Alerts.Count);
        Assert.Single(world.Alerts, a => !a.IsResolved);
    }

    [Fact]
    public async Task More_space_resolves_the_alert_and_less_space_brings_it_back_with_the_new_limit()
    {
        var world = new World();
        world.License.Subscribe(BillingInterval.Monthly, LicenseAddOns.None, "mock", "sub_1", "cus_1", Start);
        world.Stored = StorageUnits.Gb(45);
        await world.SyncAsync();

        world.AddPack();
        await world.SyncAsync();
        Assert.All(world.Alerts, a => Assert.True(a.IsResolved));

        world.Stored = StorageUnits.Gb(85);
        await world.SyncAsync();
        var again = Assert.Single(world.Alerts, a => !a.IsResolved);
        Assert.Contains("85 GB de 100 GB (85 %)", again.Message);
    }

    [Fact]
    public async Task A_video_that_does_not_fit_warns_the_club_once_a_day_until_the_space_changes()
    {
        var world = new World();
        world.License.Subscribe(BillingInterval.Monthly, LicenseAddOns.None, "mock", "sub_1", "cus_1", Start);
        world.Stored = StorageUnits.Gb(44);
        var team = await world.Space.DescribeTeamAsync(world.Club, world.License, world.Team.Id, default);

        await world.Alerts_().RefusedAsync(world.Club, team, StorageUnits.Gb(8), default);
        await world.Alerts_().RefusedAsync(world.Club, team, StorageUnits.Gb(9), default);
        await world.SyncAsync();

        var refused = Assert.Single(world.Alerts);
        Assert.Equal("Un vídeo no ha cabido en el espacio de CD Vallobín", refused.Title);
        Assert.Contains("un vídeo de 8 GB y a CD Vallobín le quedan 6 GB libres de 50 GB", refused.Message);

        world.AddPack();
        await world.SyncAsync();
        Assert.True(refused.IsResolved);
        Assert.Single(world.Alerts);
    }

    [Fact]
    public async Task Each_team_warns_about_its_own_space_and_club_wide_alerts_from_before_are_resolved()
    {
        var world = new World();
        var old = Alert.ForClub(world.Club.Id, AlertKind.VideoStorageLow, "video-storage:80:50", "Queda poco espacio de vídeo", "…", "/club/espacio", null, Start);
        world.Alerts.Add(old);
        world.AddFilial(StorageUnits.Gb(10));
        world.Stored = StorageUnits.Gb(41);

        await world.SyncAsync();

        Assert.True(old.IsResolved);
        var open = Assert.Single(world.Alerts, a => !a.IsResolved);
        Assert.Equal("Queda poco espacio de vídeo en CD Vallobín", open.Title);
    }

    private sealed class World
    {
        public static readonly DateOnly Today = DateOnly.FromDateTime(Start.UtcDateTime);

        public MutableClock Clock { get; } = new(Start);
        public Club Club { get; }
        public AccountLicense License { get; }
        public Team Team { get; } = Team.Create("CD Vallobín", "VAL", null);
        public Team Filial { get; } = Team.Create("CD Vallobín ‘B’", "VAL B", null);
        public long Stored { get; set; }
        public long FilialStored { get; set; }
        public List<Alert> Alerts { get; } = [];
        public ClubVideoSpace Space { get; }

        public World()
        {
            Club = Club.Register(Guid.NewGuid(), "CD Vallobín", Start);
            Club.AddTeam(Team.Id, Start);
            License = AccountLicense.StartForClub(Club.Id, Today, 30, Start);
            Space = new ClubVideoSpace(
                Stub<IMatchVideoStore>((method, args) => method switch
                {
                    nameof(IMatchVideoStore.SizeByTeamAsync) => Task.FromResult<IReadOnlyDictionary<Guid, long>>(
                        ((IReadOnlyCollection<Guid>)args![0]!).ToDictionary(id => id, id => id == Filial.Id ? FilialStored : Stored)),
                    _ => throw new NotSupportedException(method),
                }),
                Stub<IVideoUploadStore>((method, _) => method switch
                {
                    nameof(IVideoUploadStore.GetOpenByTeamsAsync) => Task.FromResult<IReadOnlyList<OpenVideoUpload>>([]),
                    _ => throw new NotSupportedException(method),
                }),
                Stub<Domain.Highlights.IHighlightClipStore>((method, _) => method switch
                {
                    nameof(Domain.Highlights.IHighlightClipStore.SizeByTeamAsync) => Task.FromResult<IReadOnlyDictionary<Guid, long>>(new Dictionary<Guid, long>()),
                    _ => throw new NotSupportedException(method),
                }),
                Stub<ITeamStore>((method, args) => method switch
                {
                    nameof(ITeamStore.GetByIdsAsync) => Task.FromResult<IReadOnlyList<Team>>(
                        new[] { Team, Filial }.Where(t => ((IEnumerable<Guid>)args![0]!).Contains(t.Id)).ToList()),
                    _ => throw new NotSupportedException(method),
                }),
                new Catalog(),
                Clock);
        }

        public VideoStorageAlerts Alerts_() => new(
            Stub<IAlertStore>((method, args) => method switch
            {
                nameof(IAlertStore.GetForAsync) => Task.FromResult<IReadOnlyList<Alert>>(Alerts.Where(a => a.ClubId == (Guid?)args![0]).ToList()),
                nameof(IAlertStore.Add) => Add((Alert)args![0]!),
                _ => throw new NotSupportedException(method),
            }),
            Space,
            Stub<IClubStore>((method, _) => throw new NotSupportedException(method)),
            Stub<ILicenseStore>((method, _) => throw new NotSupportedException(method)),
            Clock);

        public Task SyncAsync() => Alerts_().SyncAsync(Club, License, default);

        // Una ampliación para el equipo, que paga la licencia.
        public void AddPack()
        {
            Club.SetTeamStoragePacks(Team.Id, Club.Team(Team.Id).StoragePacks + 1);
            License.ChangeStoragePacks(Club.StoragePacks, Today, Start);
        }

        public void AddFilial(long stored)
        {
            Club.AddTeam(Filial.Id, Start.AddMinutes(1));
            FilialStored = stored;
        }

        private object? Add(Alert alert)
        {
            Alerts.Add(alert);
            return null;
        }
    }

    private sealed class Catalog : ILicensingCatalog
    {
        public Task<LicensingSettings> GetAsync(CancellationToken cancellationToken = default) => Task.FromResult(LicensingSettings.CreateDefault(Start));
        public void Invalidate() { }
    }

    private sealed class MutableClock(DateTimeOffset now) : TimeProvider
    {
        private DateTimeOffset _now = now;
        public void Advance(TimeSpan by) => _now += by;
        public override DateTimeOffset GetUtcNow() => _now;
    }

    private static T Stub<T>(Func<string, object?[]?, object?> call) where T : class
    {
        var result = DispatchProxy.Create<T, PlayerInvitationTests.StoreProxy>();
        ((PlayerInvitationTests.StoreProxy)(object)result).Call = call;
        return result;
    }
}
