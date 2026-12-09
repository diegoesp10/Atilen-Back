using Atilen.Application.Abstractions.Identity;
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
using Atilen.Domain.Referees;
using Atilen.Domain.Squads;
using Atilen.Domain.Teams;
using Atilen.Domain.Videos;

namespace Atilen.Application.Tests.Referees;

// Equipo arbitral de cada partido (de la federación y de futbolasturiano.es) y notas de los equipos.
internal sealed class RefereeFixture
{
    public static readonly DateTimeOffset Now = new(2026, 10, 27, 12, 0, 0, TimeSpan.Zero);

    public Team Home { get; } = Team.Create("CD Vallobín", "VAL", null);
    public Team Away { get; } = Team.Create("C. Hispano", "HIS", null);
    public Match Match { get; }
    public Club Club { get; } = Club.Register(Guid.NewGuid(), "CD Vallobín", Now);
    public List<Club> Clubs { get; } = [];
    public List<Coach> Coaches { get; } = [];
    public List<Squad> Squads { get; } = [];
    public InMemoryRefereeStore Store { get; } = new();
    public User ClubUser => new(ClubId: Club.Id);

    public RefereeFixture()
    {
        Match = Match.Schedule(Guid.NewGuid(), 1, Home.Id, Away.Id, Now.AddDays(-2), null, null);
        Match.RecordResult(1, 0, Now.AddDays(-2).AddHours(2));
        Club.AddTeam(Home.Id, Now);
        Clubs.Add(Club);
        var sara = Referee.Create("Ovies García, Sara", null, Now);
        Store.Referees.Add(sara);
        Store.Officials.Add(MatchOfficial.Assign(Match.Id, sara.Id, OfficialRole.Referee, "asturfutbol", Now));
    }

    private static ILicenseGate Licenses => Stub<ILicenseGate>((_, _) => Task.FromResult(true));
    private IMatchStore Matches => Stub<IMatchStore>((_, args) => Task.FromResult<Match?>((Guid)args![0]! == Match.Id ? Match : null));
    private ITeamStore Teams => Stub<ITeamStore>((method, args) => method == nameof(ITeamStore.GetByIdsAsync)
        ? Task.FromResult<IReadOnlyList<Team>>(new[] { Home, Away }.Where(t => ((IEnumerable<Guid>)args![0]!).Contains(t.Id)).ToList())
        : Task.FromResult(new[] { Home, Away }.FirstOrDefault(t => t.Id == (Guid)args![0]!)));
    private IClubStore ClubStore => Stub<IClubStore>((_, args) => Task.FromResult(Clubs.FirstOrDefault(c => c.Id == (Guid)args![0]!)));
    private ISquadStore SquadStore => Stub<ISquadStore>((_, args) =>
        Task.FromResult(Squads.FirstOrDefault(s => s.TeamId == (Guid)args![0]! && s.SeasonId == (Guid)args[1]!)));
    private ICoachStore CoachStore => Stub<ICoachStore>((_, args) => Task.FromResult(Coaches.FirstOrDefault(c => c.Id == (Guid)args![0]!)));
    private static ICompetitionStore Competitions => Stub<ICompetitionStore>((_, _) => Task.FromResult<Competition?>(null));
    private static IUnitOfWork Unit => Stub<IUnitOfWork>((_, _) => Task.FromResult(1));
    private static FakeTimeProvider Clock => new(Now);

    // Los recortes de las jugadas adjuntas; el resto de lo suyo (el vídeo, el espacio del equipo) lo prueban las pruebas de
    // jugadas destacadas: sin jugadas no se toca.
    // Los recortes de ReadyClip ya cuentan en el espacio del equipo (como los de una jugada destacada que cubre): reutilizarlos
    // no lo mira.
    public List<HighlightClip> ClipFiles { get; } = [];
    public List<MatchVideo> Videos { get; } = [];
    private IHighlightClipStore ClipStore => Stub<IHighlightClipStore>((method, args) => method switch
    {
        nameof(IHighlightClipStore.GetByIdsAsync) =>
            Task.FromResult<IReadOnlyList<HighlightClip>>(ClipFiles.Where(c => ((IEnumerable<Guid>)args![0]!).Contains(c.Id)).ToList()),
        nameof(IHighlightClipStore.FindAsync) => Task.FromResult(ClipFiles.FirstOrDefault(c =>
            c.VideoId == (Guid)args![0]! && c.StartSeconds == (decimal)args[1]! && c.EndSeconds == (decimal)args[2]!)),
        nameof(IHighlightClipStore.CountsForClubAsync) => Task.FromResult(true),
        _ => throw new NotSupportedException(method),
    });
    private IMatchVideoStore VideoStore => Stub<IMatchVideoStore>((method, args) => method == nameof(IMatchVideoStore.GetByIdAsync)
        ? Task.FromResult(Videos.FirstOrDefault(v => v.Id == (Guid)args![0]!))
        : throw new NotSupportedException(method));

    private RefereeClipAttacher Attacher
    {
        get
        {
            var space = new ClubVideoSpace(Unused<IMatchVideoStore>(), Unused<IVideoUploadStore>(), ClipStore, Teams, Unused<ILicensingCatalog>(), Clock);
            var alerts = new VideoStorageAlerts(Unused<IAlertStore>(), space, ClubStore, Unused<ILicenseStore>(), Clock);
            return new RefereeClipAttacher(VideoStore, ClipStore, ClubStore, Licenses, space, alerts, Unit, Clock);
        }
    }

    private MatchOfficialsBuilder Builder(ICurrentUser user) =>
        new(user, Licenses, Teams, ClubStore, SquadStore, Store, Competitions, new RefereeClipCards(ClipStore), Clock);

    public Task<MatchOfficialsDto> Rate(ICurrentUser user, int score, string? comment, Guid? refereeId = null) =>
        new RateRefereeHandler(user, Licenses, Matches, ClubStore, SquadStore, CoachStore, Store, Attacher, Builder(user), Unit, Clock)
            .Handle(new RateRefereeCommand(Match.Id, refereeId ?? Store.Referees[0].Id, score, comment, Confirmed: true), default);

    public Task<MatchOfficialsDto> NoVote(ICurrentUser user) =>
        new NoVoteMatchOfficialsHandler(user, Licenses, Matches, ClubStore, SquadStore, CoachStore, Store, Builder(user), Unit, Clock)
            .Handle(new NoVoteMatchOfficialsCommand(Match.Id, Confirmed: true), default);

    public Task<MatchOfficialsDto> AttachClips(ICurrentUser user, params RefereeClipRequest[] clips) =>
        new AttachRefereeClipsHandler(user, Licenses, Matches, ClubStore, SquadStore, Store, Attacher, Builder(user), Unit, Clock)
            .Handle(new AttachRefereeClipsCommand(Match.Id, Store.Referees[0].Id, clips, Confirmed: true), default);

    public Task<MatchOfficialsDto> View(ICurrentUser user) =>
        new GetMatchOfficialsHandler(Matches, Builder(user)).Handle(new GetMatchOfficialsQuery(Match.Id), default);

    // Un recorte listo del vídeo del partido, como lo deja el servicio de vídeo.
    public HighlightClip ReadyClip(decimal start, decimal end)
    {
        var video = MatchVideo.Upload(Guid.NewGuid(), Home.Id, Match.Id, Match.SeasonId, Guid.NewGuid(), VideoPart.Full, "CD Vallobín vs C. Hispano",
            "partido.mp4", "video/mp4", 2_700_000_000, "clubs/cd-vallobin/partido.mp4", Now);
        Videos.Add(video);
        var clip = HighlightClip.Cut(video, start, end, Now);
        clip.StartRendering(Now);
        clip.Rendered($"clubs/cd-vallobin/jugadas/{start}.mp4", 4_000_000, 720, Now);
        ClipFiles.Add(clip);
        return clip;
    }

    private static T Unused<T>() where T : class => Stub<T>((method, _) => throw new NotSupportedException(method));
}
