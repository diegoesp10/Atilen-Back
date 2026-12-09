using Atilen.Application.Abstractions.Videos;
using Atilen.Application.Common;
using Atilen.Application.Highlights;
using Atilen.Application.Licensing;
using Atilen.Application.Referees;
using Atilen.Application.Videos;
using Atilen.Domain.Alerts;
using Atilen.Domain.Clubs;
using Atilen.Domain.Coaches;
using Atilen.Domain.Common;
using Atilen.Domain.Competitions;
using Atilen.Domain.Highlights;
using Atilen.Domain.Licensing;
using Atilen.Domain.Matches;
using Atilen.Domain.Players;
using Atilen.Domain.Referees;
using Atilen.Domain.Squads;
using Atilen.Domain.Teams;
using Atilen.Domain.Videos;
using Atilen.Infrastructure.Videos;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Atilen.Application.Tests.Highlights;

// Jugadas destacadas (Diego, 06-12-2026): el cuerpo técnico y los jugadores de la plantilla guardan tramos del vídeo del
// partido en su biblioteca; el técnico se las manda a sus jugadores; cada tramo se recorta una vez y cuenta en el espacio
// del club; la jugada sigue aunque se borre el vídeo.
internal sealed class HighlightFixture
{
    public const long VideoBytes = 2_700_000_000;

    public FakeTimeProvider Clock { get; } = new(new DateTimeOffset(2026, 12, 6, 18, 0, 0, TimeSpan.Zero));
    public Club Club { get; }
    public AccountLicense License { get; }
    public Team Team { get; } = Team.Create("CD Vallobín", "VAL", null);
    public Team Rival { get; } = Team.Create("Real Titánico", "TIT", null);
    public Coach Uploader { get; }
    public Coach Assistant { get; }
    public Player PelayoAccount { get; }
    public Player IyanAccount { get; }
    public Match Played { get; }
    public Squad Squad { get; }
    public SquadPlayer Pelayo { get; }
    public SquadPlayer Iyan { get; }
    public SquadPlayer Xuan { get; }
    public MatchVideo Video { get; }
    public MemoryClips Clips { get; } = new();
    public MemoryHighlights Highlights { get; } = new();
    public InMemoryRefereeStore Referees { get; } = new();
    public List<Club> OtherClubs { get; } = [];
    public List<Alert> Alerts { get; } = [];
    public List<Squad> OtherSquads { get; } = [];
    public List<AccountLicense> OwnLicenses { get; } = [];
    public LicensingSettings Settings { get; }
    public List<string> DeletedFiles { get; } = [];
    public List<string> Published { get; } = [];
    public FakeClipper Clipper { get; } = new();
    public MemoryVideoTickets Tickets { get; }
    public ClubVideoSpace Space { get; }
    public long Stored { get; set; }
    public int Wakes { get; private set; }

    public User CoachUser => new(Uploader.UserId, CoachId: Uploader.Id);
    public User AssistantUser => new(Assistant.UserId, CoachId: Assistant.Id);
    public User PelayoUser => new(PelayoAccount.UserId, PlayerId: PelayoAccount.Id);
    public User ClubUser => new(Club.UserId, ClubId: Club.Id);

    private readonly IOptions<HighlightOptions> _options;
    private readonly string _work = Path.Combine(Path.GetTempPath(), "tt-jugadas-" + Guid.NewGuid().ToString("N"));

    public HighlightFixture(int perPlayer = LicensingSettings.DefaultHighlightsPerPlayer, int perAccount = LicensingSettings.DefaultHighlightsPerAccount)
    {
        var now = Clock.GetUtcNow();
        _options = Options.Create(new HighlightOptions { MaxAttempts = 2 });
        Clips.Holders = Highlights;
        Clips.Ratings = Referees;
        Highlights.Clips = Clips;
        Settings = LicensingSettings.CreateDefault(now);
        Settings.Update(Settings.Currency, Settings.TrialDays, Settings.TrialStaffSeats, Settings.MaxStaffSeats, Settings.ExpiryAlertDays,
            Settings.Prices.Select(p => new LicensePriceTerms(p.Item, p.MonthlyPriceCents, p.YearlyPriceCents, null, null)).ToList(), now,
            highlightsPerPlayer: perPlayer, highlightsPerAccount: perAccount);
        Club = Club.Register(Guid.NewGuid(), "CD Vallobín", now);
        Club.AddTeam(Team.Id, now);
        License = AccountLicense.StartForClub(Club.Id, DateOnly.FromDateTime(now.UtcDateTime), 30, now);
        Uploader = Coach.Register(Guid.NewGuid(), "Abel Pablo", now);
        Assistant = Coach.Register(Guid.NewGuid(), "Nel Ayudante", now);
        PelayoAccount = Player.Register(Guid.NewGuid(), "Pelayo Fernández", Position.Forward, null, now);
        IyanAccount = Player.Register(Guid.NewGuid(), "Iyán Suárez", Position.Midfielder, null, now);

        var competition = Competition.Create("Liga", "Primera", CompetitionLevel.Regional, 1, null, "Asturias", null);
        var season = competition.AddSeason("2026/2027", new(2026, 8, 1), new(2027, 6, 30), null);
        Played = Match.Schedule(season.Id, 1, Team.Id, Rival.Id, now.AddDays(-2), null, null);

        Squad = Squad.Create(Team.Id, season.Id, Uploader.Id, now);
        Squad.AddStaff(Assistant.Id, StaffRole.AssistantCoach, now);
        Pelayo = Squad.LinkPlayer(Squad.AddPlayer("Pelayo Fernández", Position.Forward, null, null, now).Id, PelayoAccount.Id);
        Iyan = Squad.LinkPlayer(Squad.AddPlayer("Iyán Suárez", Position.Midfielder, null, null, now).Id, IyanAccount.Id);
        Xuan = Squad.AddPlayer("Xuan Sin Cuenta", Position.Defender, null, null, now);

        // 90 minutos en 2,7 GB: unos 500 KB por segundo.
        Video = MatchVideo.Upload(Squad.Id, Team.Id, Played.Id, season.Id, Uploader.Id, VideoPart.Full, "CD Vallobín vs Real Titánico 04-12-2026",
            "partido.mp4", "video/mp4", VideoBytes, "clubs/cd-vallobin/partido.mp4", now);
        Video.StartProcessing(now);
        Video.KeepOriginal(5400, 1080, now);

        // La caché caduca las entradas con el reloj de verdad: el ticket tiene que salir con ese mismo reloj (con el de la prueba,
        // fijo en el pasado, caducaba al crearse en cuanto pasaban unas horas desde esa fecha).
        Tickets = new MemoryVideoTickets(new MemoryCache(new MemoryCacheOptions()), Options.Create(new VideoOptions()), TimeProvider.System);
        Space = new ClubVideoSpace(VideoStore, UploadStore, Clips, TeamStore, Catalog, Clock);
    }

    public Task<HighlightDto> Create(User user, IReadOnlyList<Guid>? players = null, decimal start = 754.34m, decimal end = 769m, bool send = false) =>
        new CreateHighlightHandler(user, VideoStore, SquadStore, ClubStore, CoachStore, Clips, Highlights, Sending, Cards(user), Gate, Space,
                StorageAlerts, Signal, Allowances, Unit, Clock)
            .Handle(new CreateHighlightCommand(Video.Id, start, end, "Golazo de Pelayo", HighlightKind.Goal, HighlightOrigin.Manual, players ?? [], send), default);

    public SendHighlightHandler Send(User user) => new(user, Highlights, Clips, SquadStore, ClubStore, CoachStore, Sending, Unit, Clock);

    public GetHighlightRecipientsHandler Recipients(User user) => new(user, Highlights, Clips, SquadStore, ClubStore, PlayerStore, Allowances, Clock);

    public Task<HighlightQuotaDto> Quota(User user) =>
        new GetMyHighlightQuotaHandler(user, SquadStore, ClubStore, Gate, Allowances).Handle(new(), default);

    public HighlightCoverRelease Release() => new(Highlights, ClubStore, SquadStore, AlertStore, Catalog);

    public GetClubHighlightsHandler ClubView() => new(ClubUser, ClubStore, SquadStore, TeamStore, PlayerStore, Highlights, Cards(ClubUser), Catalog);

    public void GiveOwnLicense(Player player) =>
        OwnLicenses.Add(AccountLicense.StartForPlayer(player.Id, DateOnly.FromDateTime(Clock.GetUtcNow().UtcDateTime), 30, Clock.GetUtcNow()));

    public DeleteHighlightHandler Delete(User user) => new(user, Highlights, Clips, Storage, Unit);

    public IssueHighlightTicketHandler IssueTicket(User user) => new(user, Highlights, Clips, ClubStore, Tickets);

    public OpenHighlightStreamHandler OpenStream() => new(Tickets, Highlights, Clips, Storage);

    public GetClubStorageHandler StorageReport() =>
        new(ClubUser, ClubStore, Gate, TeamStore, MatchStore, CoachStore, VideoStore, UploadStore, Clips, Catalog, Clock);

    public IssueClubClipTicketHandler IssueClubClipTicket(User user) => new(user, ClubStore, Clips, Tickets);

    public OpenClubClipStreamHandler OpenClubClip() => new(Tickets, Clips, Storage);

    public GetClubClipPosterHandler ClubClipPoster(User user) => new(user, ClubStore, Clips);

    public ListMyHighlightsHandler List(User user) => new(user, Highlights, Cards(user));

    public HighlightRenderer Renderer() => new(Clips, VideoStore, MatchStore, TeamStore, ClubStore, Storage, Clipper, _options, Unit, Clock,
        NullLogger<HighlightRenderer>.Instance);

    public RefereeClipRequest Clip(
        decimal start, decimal end, RefereeCallVerdict verdict = RefereeCallVerdict.Wrong, RefereeCallKind call = RefereeCallKind.Foul,
        int? minute = null, string? note = null) => new(Video.Id, start, end, verdict, call, minute, note);

    // La nota al árbitro del partido con jugadas, en nombre del equipo de la cuenta (el partido ya jugado).
    public Task<MatchOfficialsDto> RateWithClips(User user, params RefereeClipRequest[] clips)
    {
        var now = Clock.GetUtcNow();
        if (Played.Status != MatchStatus.Played) Played.RecordResult(0, 1, now);
        if (Referees.Officials.Count == 0)
        {
            var referee = Referee.Create("Ovalle Arias, Samuel", null, now);
            Referees.Referees.Add(referee);
            Referees.Officials.Add(MatchOfficial.Assign(Played.Id, referee.Id, OfficialRole.Referee, "asturfutbol", now));
        }
        var attacher = new RefereeClipAttacher(VideoStore, Clips, ClubStore, Gate, Space, StorageAlerts, Unit, Clock);
        return new RateRefereeHandler(user, Gate, MatchStore, ClubStore, SquadStore, CoachStore, Referees, attacher, Officials(user), Unit, Clock)
            .Handle(new RateRefereeCommand(Played.Id, Referees.Referees[0].Id, 3, null, Confirmed: true, Clips: clips), default);
    }

    public Task<VideoStreamDto> OpenRefereeClip(Guid ratingClipId) =>
        new OpenRefereeClipStreamHandler(Referees, Clips, Storage).Handle(new(ratingClipId), default);

    private MatchOfficialsBuilder Officials(User user) =>
        new(user, Gate, TeamStore, ClubStore, SquadStore, Referees, Competitions, new RefereeClipCards(Clips), Clock);

    private ICompetitionStore Competitions => Stub<ICompetitionStore>((method, _) => method == nameof(ICompetitionStore.GetBySeasonAsync)
        ? Task.FromResult<Competition?>(null)
        : throw new NotSupportedException(method));

    // Lo que deja el recortador al terminar, sin pasar por ffmpeg.
    public void Render(HighlightClip clip, string key, long sizeBytes = 4_000_000)
    {
        clip.StartRendering(Clock.GetUtcNow());
        clip.Rendered(key, sizeBytes, 720, Clock.GetUtcNow());
    }

    private HighlightCards Cards(User user) => new(Clips, MatchStore, TeamStore, SquadStore, ClubStore, user, Clock);

    private HighlightSending Sending => new(Highlights, PlayerStore, AlertStore, TeamStore, MatchStore, Allowances);

    private HighlightAllowances Allowances => new(Highlights, LicenseStore, Catalog, Clock);

    private ILicenseStore LicenseStore => Stub<ILicenseStore>((method, args) => method switch
    {
        nameof(ILicenseStore.GetByPlayersAsync) => Task.FromResult<IReadOnlyList<AccountLicense>>(
            OwnLicenses.Where(l => ((IReadOnlyCollection<Guid>)args![0]!).Contains(l.PlayerId!.Value)).ToList()),
        _ => throw new NotSupportedException(method),
    });

    private VideoStorageAlerts StorageAlerts => new(AlertStore, Space, ClubStore,
        Stub<ILicenseStore>((method, _) => throw new NotSupportedException(method)), Clock);

    private IHighlightRenderSignal Signal => Stub<IHighlightRenderSignal>((method, _) => method == nameof(IHighlightRenderSignal.Wake)
        ? Wake()
        : throw new NotSupportedException(method));

    private IMatchVideoStore VideoStore => Stub<IMatchVideoStore>((method, args) => method switch
    {
        nameof(IMatchVideoStore.GetByIdAsync) => Task.FromResult((Guid)args![0]! == Video.Id ? Video : null),
        nameof(IMatchVideoStore.SizeByTeamAsync) => Task.FromResult<IReadOnlyDictionary<Guid, long>>(new Dictionary<Guid, long> { [Team.Id] = Stored }),
        nameof(IMatchVideoStore.GetByTeamsAsync) => Task.FromResult<IReadOnlyList<MatchVideo>>(
            !Video.IsDeleted && ((IReadOnlyCollection<Guid>)args![0]!).Contains(Video.TeamId) ? [Video] : []),
        _ => throw new NotSupportedException(method),
    });

    private IVideoUploadStore UploadStore => Stub<IVideoUploadStore>((method, _) => method == nameof(IVideoUploadStore.GetOpenByTeamsAsync)
        ? Task.FromResult<IReadOnlyList<OpenVideoUpload>>([])
        : throw new NotSupportedException(method));

    private ISquadStore SquadStore => Stub<ISquadStore>((method, args) => method switch
    {
        nameof(ISquadStore.GetByIdAsync) => Task.FromResult((Guid)args![0]! == Squad.Id ? Squad : null),
        nameof(ISquadStore.GetByIdsAsync) => Task.FromResult<IReadOnlyList<Squad>>(((IEnumerable<Guid>)args![0]!).Contains(Squad.Id) ? [Squad] : []),
        nameof(ISquadStore.GetByPlayerAsync) => Task.FromResult(AllSquads.FirstOrDefault(s => s.IsMember((Guid)args![0]!))),
        nameof(ISquadStore.GetAllByPlayerAsync) => Task.FromResult<IReadOnlyList<Squad>>(
            AllSquads.Where(s => s.Players.Any(p => p.PlayerId == (Guid)args![0]!)).ToList()),
        nameof(ISquadStore.GetByTeamIdsAsync) => Task.FromResult<IReadOnlyList<Squad>>(
            AllSquads.Where(s => ((IEnumerable<Guid>)args![0]!).Contains(s.TeamId)).ToList()),
        _ => throw new NotSupportedException(method),
    });

    private IEnumerable<Squad> AllSquads => OtherSquads.Prepend(Squad);

    private IEnumerable<Club> AllClubs => OtherClubs.Prepend(Club);

    private IClubStore ClubStore => Stub<IClubStore>((method, args) => method switch
    {
        nameof(IClubStore.GetByTeamAsync) => Task.FromResult(AllClubs.FirstOrDefault(c => c.Manages((Guid)args![0]!))),
        nameof(IClubStore.GetByIdsAsync) => Task.FromResult<IReadOnlyList<Club>>([Club]),
        nameof(IClubStore.GetByIdAsync) => Task.FromResult(AllClubs.FirstOrDefault(c => c.Id == (Guid)args![0]!)),
        nameof(IClubStore.GetByUserIdAsync) => Task.FromResult(AllClubs.FirstOrDefault(c => c.UserId == (Guid)args![0]!)),
        _ => throw new NotSupportedException(method),
    });

    private ICoachStore CoachStore => Stub<ICoachStore>((method, args) => method switch
    {
        nameof(ICoachStore.GetByUserIdAsync) => Task.FromResult(new[] { Uploader, Assistant }.FirstOrDefault(c => c.UserId == (Guid)args![0]!)),
        nameof(ICoachStore.GetByIdsAsync) => Task.FromResult<IReadOnlyList<Coach>>(
            new[] { Uploader, Assistant }.Where(c => ((IEnumerable<Guid>)args![0]!).Contains(c.Id)).ToList()),
        _ => throw new NotSupportedException(method),
    });

    private IPlayerStore PlayerStore => Stub<IPlayerStore>((method, args) => method switch
    {
        nameof(IPlayerStore.GetByIdsAsync) => Task.FromResult<IReadOnlyList<Player>>(
            new[] { PelayoAccount, IyanAccount }.Where(p => ((IEnumerable<Guid>)args![0]!).Contains(p.Id)).ToList()),
        _ => throw new NotSupportedException(method),
    });

    private ITeamStore TeamStore => Stub<ITeamStore>((method, _) => method switch
    {
        nameof(ITeamStore.GetByIdsAsync) => Task.FromResult<IReadOnlyList<Team>>([Team, Rival]),
        _ => throw new NotSupportedException(method),
    });

    private IMatchStore MatchStore => Stub<IMatchStore>((method, args) => method switch
    {
        nameof(IMatchStore.GetByIdAsync) => Task.FromResult((Guid)args![0]! == Played.Id ? Played : null),
        nameof(IMatchStore.GetByIdsAsync) => Task.FromResult<IReadOnlyList<Match>>(((IEnumerable<Guid>)args![0]!).Contains(Played.Id) ? [Played] : []),
        _ => throw new NotSupportedException(method),
    });

    private IAlertStore AlertStore => Stub<IAlertStore>((method, args) => method switch
    {
        nameof(IAlertStore.GetForAsync) => Task.FromResult<IReadOnlyList<Alert>>(Alerts.Where(a => a.ClubId == (Guid?)args![0]).ToList()),
        nameof(IAlertStore.Add) => AddAlert((Alert)args![0]!),
        _ => throw new NotSupportedException(method),
    });

    private ILicenseGate Gate => Stub<ILicenseGate>((method, _) => method switch
    {
        nameof(ILicenseGate.EnsureForClubAsync) => Task.FromResult(License),
        nameof(ILicenseGate.IsViewerLicensedAsync) => Task.FromResult(true),
        nameof(ILicenseGate.StatusForTeamAsync) => Task.FromResult(License.StatusOn(SquadAccess.Today(Clock))),
        _ => throw new NotSupportedException(method),
    });

    private ILicensingCatalog Catalog => Stub<ILicensingCatalog>((method, _) => method == nameof(ILicensingCatalog.GetAsync)
        ? Task.FromResult(Settings)
        : throw new NotSupportedException(method));

    // Un almacén de mentira: el archivo de trabajo es un archivo temporal y lo publicado sale con un enlace firmado.
    private IVideoStorage Storage => Stub<IVideoStorage>((method, args) => method switch
    {
        nameof(IVideoStorage.NewWorkFile) => NewWorkFile((string)args![0]!),
        nameof(IVideoStorage.DiscardWorkFile) => Discard((string)args![0]!),
        nameof(IVideoStorage.ProcessingLinkAsync) => Task.FromResult<Uri?>(new Uri($"https://r2.example/{args![0]}?firma")),
        nameof(IVideoStorage.LocalCopyAsync) => Task.FromResult(new VideoLocalCopy(Path.Combine(_work, "partido.mp4"))),
        nameof(IVideoStorage.PublishAsync) => Task.FromResult(Publish((VideoObjectName)args![1]!)),
        nameof(IVideoStorage.DirectLinkAsync) => Task.FromResult<Uri?>(new Uri($"https://r2.example/{args![0]}")),
        nameof(IVideoStorage.DeleteAsync) => DeleteFile((string)args![0]!),
        _ => throw new NotSupportedException(method),
    });

    private static IUnitOfWork Unit => Stub<IUnitOfWork>((_, _) => Task.FromResult(1));

    private Task DeleteFile(string key)
    {
        DeletedFiles.Add(key);
        return Task.CompletedTask;
    }

    private object? Wake()
    {
        Wakes++;
        return null;
    }

    private object? AddAlert(Alert alert)
    {
        Alerts.Add(alert);
        return null;
    }

    private string NewWorkFile(string extension)
    {
        Directory.CreateDirectory(_work);
        return Path.Combine(_work, Guid.NewGuid().ToString("N") + extension);
    }

    private static object? Discard(string file)
    {
        File.Delete(file);
        return null;
    }

    private string Publish(VideoObjectName name)
    {
        var key = $"{name.Folder}/{name.Stem}-1a2b3c4d5e6f{name.Extension}";
        Published.Add(key);
        return key;
    }
}
