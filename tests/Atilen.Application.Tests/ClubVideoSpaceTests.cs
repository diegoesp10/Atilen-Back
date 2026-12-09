using System.Reflection;
using Atilen.Application.Common;
using Atilen.Application.Licensing;
using Atilen.Application.Videos;
using Atilen.Domain.Clubs;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Highlights;
using Atilen.Domain.Licensing;
using Atilen.Domain.Teams;
using Atilen.Domain.Videos;

namespace Atilen.Application.Tests;

// El espacio de vídeo de cada equipo de un club: lo que incluye cada equipo más sus ampliaciones, contra lo que ocupan sus
// vídeos, sus jugadas destacadas recortadas y lo que reservan sus subidas abiertas.
public class ClubVideoSpaceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = DateOnly.FromDateTime(Now.UtcDateTime);

    [Fact]
    public async Task In_the_trial_each_team_has_the_included_space_and_counts_its_own_videos_highlights_and_uploads()
    {
        var world = new World();
        world.Stored[world.First.Id] = StorageUnits.Gb(29);
        world.Highlights[world.First.Id] = StorageUnits.Gb(1);
        world.Stored[world.Filial.Id] = StorageUnits.Gb(15);
        world.Open.Add(world.Upload(world.Filial.Id, StorageUnits.Gb(3)));

        var summary = await world.Space().DescribeAsync(world.Club, world.License, default);

        Assert.Equal((50, 50, StorageUnits.Gb(100), StorageUnits.Gb(48), false), (summary.IncludedGb, summary.PackGb, summary.LimitBytes, summary.UsedBytes, summary.Full));
        Assert.Equal(
            [("CD Vallobín", StorageUnits.Gb(50), StorageUnits.Gb(30)), ("CD Vallobín ‘B’", StorageUnits.Gb(50), StorageUnits.Gb(18))],
            summary.Teams.Select(t => (t.TeamName, t.LimitBytes, t.UsedBytes)).ToList());
    }

    [Fact]
    public async Task A_video_that_does_not_fit_its_team_is_refused_even_if_another_team_has_room()
    {
        var world = new World();
        world.Stored[world.First.Id] = StorageUnits.Gb(45);
        world.Open.Add(world.Upload(world.First.Id, StorageUnits.Gb(3)));

        var first = await world.Space().DescribeTeamAsync(world.Club, world.License, world.First.Id, default);
        var filial = await world.Space().DescribeTeamAsync(world.Club, world.License, world.Filial.Id, default);
        var error = ClubVideoSpace.Full(2_500_000_000, first);

        Assert.Equal((StorageUnits.Gb(2), StorageUnits.Gb(50)), (first.FreeBytes, filial.FreeBytes));
        Assert.Equal(ErrorCode.VideoClubStorageFull, error.Code);
        Assert.Contains("2,5 GB", error.Message);
        Assert.Contains("a CD Vallobín le quedan 2 GB libres de 50 GB", error.Message);
    }

    [Fact]
    public async Task Expired_uploads_no_longer_hold_space_and_packs_add_their_gigabytes_to_their_team()
    {
        var world = new World();
        world.License.Subscribe(BillingInterval.Monthly, new LicenseAddOns(0, 2, 0), "mock", "sub_1", "cus_1", Now);
        world.Club.SetTeamStoragePacks(world.First.Id, 2);
        world.License.ChangeStoragePacks(world.Club.StoragePacks, Today, Now);
        world.Stored[world.First.Id] = StorageUnits.Gb(120);
        world.Open.Add(world.Upload(world.First.Id, StorageUnits.Gb(6), expired: true));

        var summary = await world.Space().DescribeAsync(world.Club, world.License, default);

        Assert.Equal((2, StorageUnits.Gb(200), StorageUnits.Gb(120)), (summary.Packs, summary.LimitBytes, summary.UsedBytes));
        Assert.Equal([(2, StorageUnits.Gb(150)), (0, StorageUnits.Gb(50))], summary.Teams.Select(t => (t.Packs, t.LimitBytes)).ToList());
    }

    [Fact]
    public async Task Reducing_a_team_space_below_what_its_videos_take_is_refused()
    {
        var world = new World();
        world.License.Subscribe(BillingInterval.Monthly, new LicenseAddOns(0, 2, 0), "mock", "sub_1", "cus_1", Now);
        world.Stored[world.First.Id] = StorageUnits.Gb(70);
        var settings = LicensingSettings.CreateDefault(Now);

        await world.Space().EnsureTeamFitsAsync(world.Club, world.License, settings, world.First.Id, 1, default);
        await world.Space().EnsureTeamFitsAsync(world.Club, world.License, settings, world.Filial.Id, 0, default);
        var error = await Assert.ThrowsAsync<ConflictException>(() =>
            world.Space().EnsureTeamFitsAsync(world.Club, world.License, settings, world.First.Id, 0, default));

        Assert.Equal(ErrorCode.LicenseStorageTooSmall, error.Code);
        Assert.Contains("Los vídeos de CD Vallobín ocupan 70 GB", error.Message);
    }

    private sealed class World
    {
        public Team First { get; } = Team.Create("CD Vallobín", "VAL", null);
        public Team Filial { get; } = Team.Create("CD Vallobín ‘B’", "VAL B", null);
        public Club Club { get; }
        public AccountLicense License { get; }
        public Dictionary<Guid, long> Stored { get; } = [];
        public Dictionary<Guid, long> Highlights { get; } = [];
        public List<OpenVideoUpload> Open { get; } = [];

        public World()
        {
            Club = Club.Register(Guid.NewGuid(), "CD Vallobín", Now);
            Club.AddTeam(First.Id, Now);
            Club.AddTeam(Filial.Id, Now.AddMinutes(1));
            License = AccountLicense.StartForClub(Club.Id, Today, 30, Now);
        }

        public OpenVideoUpload Upload(Guid teamId, long sizeBytes, bool expired = false)
        {
            var started = expired ? Now.AddDays(-3) : Now;
            var session = VideoUploadSession.Begin(
                Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), VideoPart.Full, "partido.mp4", "video/mp4", sizeBytes,
                8 * 1024 * 1024, "fakedatos/clubs/cd-vallobin/x.mp4|up", started, TimeSpan.FromHours(24));
            return new OpenVideoUpload(session, teamId);
        }

        public ClubVideoSpace Space() => new(
            Stub<IMatchVideoStore>((method, args) => method switch
            {
                nameof(IMatchVideoStore.SizeByTeamAsync) => Task.FromResult<IReadOnlyDictionary<Guid, long>>(
                    Stored.Where(pair => ((IReadOnlyCollection<Guid>)args![0]!).Contains(pair.Key)).ToDictionary()),
                _ => throw new NotSupportedException(method),
            }),
            Stub<IVideoUploadStore>((method, args) => method switch
            {
                nameof(IVideoUploadStore.GetOpenByTeamsAsync) => Task.FromResult<IReadOnlyList<OpenVideoUpload>>(
                    Open.Where(u => !u.Session.IsExpired((DateTimeOffset)args![1]!)).ToList()),
                _ => throw new NotSupportedException(method),
            }),
            Stub<IHighlightClipStore>((method, args) => method switch
            {
                nameof(IHighlightClipStore.SizeByTeamAsync) => Task.FromResult<IReadOnlyDictionary<Guid, long>>(
                    Highlights.Where(pair => ((IReadOnlyCollection<Guid>)args![0]!).Contains(pair.Key)).ToDictionary()),
                _ => throw new NotSupportedException(method),
            }),
            Stub<ITeamStore>((method, args) => method switch
            {
                nameof(ITeamStore.GetByIdsAsync) => Task.FromResult<IReadOnlyList<Team>>(
                    new[] { First, Filial }.Where(t => ((IEnumerable<Guid>)args![0]!).Contains(t.Id)).ToList()),
                _ => throw new NotSupportedException(method),
            }),
            new Catalog(),
            new FixedClock(Now));
    }

    private sealed class Catalog : ILicensingCatalog
    {
        public Task<LicensingSettings> GetAsync(CancellationToken cancellationToken = default) => Task.FromResult(LicensingSettings.CreateDefault(Now));
        public void Invalidate() { }
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private static T Stub<T>(Func<string, object?[]?, object?> call) where T : class
    {
        var result = DispatchProxy.Create<T, PlayerInvitationTests.StoreProxy>();
        ((PlayerInvitationTests.StoreProxy)(object)result).Call = call;
        return result;
    }
}
