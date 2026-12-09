using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Videos;
using Atilen.Application.Performances;
using Atilen.Application.Squads.MatchSheet;
using Atilen.Application.Squads.Suspensions;
using Atilen.Application.Videos.Analysis;
using Atilen.Domain.Clubs;
using Atilen.Domain.Coaches;
using Atilen.Domain.Common;
using Atilen.Domain.Competitions;
using Atilen.Domain.Matches;
using Atilen.Domain.OfficialSheets;
using Atilen.Domain.Performances;
using Atilen.Domain.Players;
using Atilen.Domain.Squads;
using Atilen.Domain.Teams;
using Atilen.Domain.Trainings;
using Atilen.Domain.Videos;
using Microsoft.Extensions.Options;

namespace Atilen.Application.Tests.VideoAnalysis;

// La propuesta del vídeo en la API: quién la ve, quién la relanza y cómo se vuelca al acta interna. Pedirla, cancelarla
// y volcarla es del cuerpo técnico vigente; el club del equipo y el administrador solo la consultan.
internal sealed class AnalysisProposalFixture
{
    public static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    public static OfficialLineData Line(MatchSide side, int shirt, string name) => new(side, shirt, name, true, 0, null, 90, 0, 0, 0, 0, false);

    public static MatchSheetEntryInput PlayedLine(Guid squadPlayerId) =>
        new(squadPlayerId, Played: true, Started: true, MinutesPlayed: 90, Goals: 0, Assists: 0, Shots: 0, ShotsOnTarget: 0,
            KeyPasses: 0, Tackles: 0, Interceptions: 0, Saves: 0, YellowCards: 0, RedCard: false, Notes: null);

    public Club Club { get; } = Club.Register(Guid.NewGuid(), "CD Vallobín", Now);
    public Coach Coach { get; } = Coach.Register(Guid.NewGuid(), "Abel Pablo", Now);
    public List<Club> OtherClubs { get; } = [];
    public Team Team { get; } = Team.Create("CD Vallobín", "VAL", null);
    public Team Rival { get; } = Team.Create("Real Titánico", "TIT", null);
    public Competition Competition { get; } = Competition.Create("Liga", "Primera", CompetitionLevel.Regional, 1, null, "Asturias", null);
    public Match Played { get; }
    public Squad Squad { get; }
    public SquadPlayer Pelayo { get; }
    public MatchVideo Video { get; }
    public MatchVideoAnalysis Analysis => Analyses.Items.Single();
    public FakeVideoStore Videos { get; } = new();
    public FakeAnalysisStore Analyses { get; } = new();
    public FakeAnalyzerHeartbeats Heartbeats { get; } = new();
    public List<PlayerMatchPerformance> Performances { get; } = [];
    public List<TeamMatchStats> TeamStats { get; } = [];
    public User ClubUser => new(ClubId: Club.Id, UserId: Club.UserId);
    public User StaffUser => new(CoachId: Coach.Id, UserId: Coach.UserId);
    public OfficialMatchSheet? Sheet { get; set; }
    public int Saves { get; private set; }
    private readonly bool _enabled;

    public AnalysisProposalFixture(bool enabled = true)
    {
        _enabled = enabled;
        var season = Competition.AddSeason("2026/2027", new(2026, 8, 1), new(2027, 6, 30), null);
        Competition.MarkCurrent(season.Id);
        Club.AddTeam(Team.Id, Now);
        Played = Match.Schedule(season.Id, 1, Team.Id, Rival.Id, Now.AddDays(-2), null, null);
        Played.RecordResult(2, 1, Now.AddDays(-2).AddHours(2));
        Squad = Squad.Open(Team.Id, season.Id, Now);
        Squad.AddStaff(Coach.Id, StaffRole.HeadCoach, Now);
        Pelayo = Squad.AddPlayer("Pelayo Fernández", Position.Forward, 9, null, Now);
        Squad.AddPlayer("Nel Suárez", Position.Goalkeeper, 1, null, Now);

        Video = MatchVideo.Upload(Squad.Id, Team.Id, Played.Id, season.Id, null, VideoPart.Full, "Partido", "partido.mp4", "video/mp4",
            50_000_000, "original.mp4", Now.AddHours(-3), Club.Id);
        Video.StartProcessing(Now.AddHours(-3));
        Video.KeepOriginal(5782, 1080, Now.AddHours(-2));
        Videos.Items.Add(Video);
        Analyses.Videos = Videos;
    }

    // El analizador ya ha pasado por el vídeo: propuesta lista y los recortes de dos de los tres jugadores.
    public void Analyzed(string? proposalJson = null)
    {
        var analysis = MatchVideoAnalysis.Queue(Video, Now.AddHours(-2));
        analysis.Start(Now.AddHours(-2));
        var run = VideoAnalysisSamples.Run();
        analysis.Complete(new VideoAnalysisOutcome(run.OutputPath, run.AnalyzerName, run.AnalyzerVersion, VideoAnalysisModel.Describe(run.Models), proposalJson ?? run.ProposalJson, run.Frames,
            run.BallFramesPct, run.CalibratedFramesPct, run.AnalyzedSeconds, run.PitchLengthM, run.PitchWidthM), Now.AddHours(-1));
        Analyses.Items.Add(analysis);
        Analyses.Crops[analysis.Id] = run.Crops.Select(c => new VideoAnalysisCrop(analysis.Id, c.Key, c.Value)).ToList();
    }

    // Nuestro equipo es el 0, sus dos jugadores seguidos son Pelayo y se aceptan todos los datos de equipo.
    public ApplyVideoAnalysisCommand Everything() => new(
        Squad.Id, Played.Id,
        [new ApplyVideoPart(Video.Id, 0, [new(696, Pelayo.Id), new(781, Pelayo.Id)])],
        Enum.GetValues<VideoTeamField>(), false);

    private ISquadStore SquadStore => Stub<ISquadStore>((method, args) => method switch
    {
        nameof(ISquadStore.GetByIdAsync) => Task.FromResult((Guid)args![0]! == Squad.Id ? Squad : null),
        nameof(ISquadStore.GetAccessAsync) => SquadAccessStub.For(Squad, OtherClubs.Append(Club), args!),
        _ => throw new NotSupportedException(method),
    });
    private IClubStore Clubs => Stub<IClubStore>((_, args) =>
        Task.FromResult(OtherClubs.Append(Club).FirstOrDefault(c => c.Id == (Guid)args![0]! || c.UserId == (Guid)args[0]!)));
    private IOfficialSheetStore Sheets => Stub<IOfficialSheetStore>((method, _) => method switch
    {
        nameof(IOfficialSheetStore.GetByMatchAsync) => Task.FromResult(Sheet),
        nameof(IOfficialSheetStore.GetAvailableLinesByMatchIdsAsync) => Task.FromResult<IReadOnlyList<OfficialMatchSheet>>(new[] { Sheet }.OfType<OfficialMatchSheet>().ToList()),
        _ => throw new NotSupportedException(method),
    });
    private SuspensionReader Suspensions => new(Matches, PerformanceStore, Sheets, new FakeCommitteeStore(), Teams, TimeProvider.System);
    private ICoachStore Coaches => Stub<ICoachStore>((method, args) => method switch
    {
        nameof(ICoachStore.GetByUserIdAsync) => Task.FromResult((Guid)args![0]! == Coach.UserId ? Coach : null),
        nameof(ICoachStore.GetByIdAsync) => Task.FromResult((Guid)args![0]! == Coach.Id ? Coach : null),
        _ => throw new NotSupportedException(method),
    });
    private IMatchStore Matches => Stub<IMatchStore>((method, args) => method switch
    {
        nameof(IMatchStore.GetByIdAsync) => Task.FromResult((Guid)args![0]! == Played.Id ? Played : null),
        nameof(IMatchStore.GetTeamMatchesAsync) => Task.FromResult<IReadOnlyList<Match>>([Played]),
        _ => throw new NotSupportedException(method),
    });
    private ITeamStore Teams => Stub<ITeamStore>((method, args) => method switch
    {
        nameof(ITeamStore.GetByIdsAsync) => Task.FromResult<IReadOnlyList<Team>>([Team, Rival]),
        nameof(ITeamStore.GetByIdAsync) => Task.FromResult(new[] { Team, Rival }.FirstOrDefault(t => t.Id == (Guid)args![0]!)),
        _ => throw new NotSupportedException(method),
    });
    private ICompetitionStore Competitions => Stub<ICompetitionStore>((_, _) => Task.FromResult<Competition?>(Competition));
    private IPerformanceStore PerformanceStore => Stub<IPerformanceStore>((method, args) => method switch
    {
        nameof(IPerformanceStore.GetBySquadAndMatchAsync) => Task.FromResult<IReadOnlyList<PlayerMatchPerformance>>(
            Performances.Where(p => p.SquadId == (Guid)args![0]! && p.MatchId == (Guid)args[1]!).ToList()),
        nameof(IPerformanceStore.GetBySquadAsync) => Task.FromResult<IReadOnlyList<PlayerMatchPerformance>>(Performances.Where(p => p.SquadId == (Guid)args![0]!).ToList()),
        nameof(IPerformanceStore.Add) => Run(() => Performances.Add((PlayerMatchPerformance)args![0]!)),
        _ => throw new NotSupportedException(method),
    });
    private static IPlayerStore Players => Stub<IPlayerStore>((_, _) => Task.FromResult<IReadOnlyList<Player>>([]));
    private ITeamMatchStatsStore TeamStatsStore => Stub<ITeamMatchStatsStore>((method, args) => method switch
    {
        nameof(ITeamMatchStatsStore.GetAsync) => Task.FromResult(TeamStats.FirstOrDefault(s => s.SquadId == (Guid)args![0]! && s.MatchId == (Guid)args[1]!)),
        nameof(ITeamMatchStatsStore.Add) => Run(() => TeamStats.Add((TeamMatchStats)args![0]!)),
        _ => throw new NotSupportedException(method),
    });
    private IUnitOfWork Unit => Stub<IUnitOfWork>((_, _) => Task.FromResult(++Saves));
    private static ICallUpStore NoCallUps => Stub<ICallUpStore>((method, _) => method switch
    {
        nameof(ICallUpStore.GetByMatchAsync) => Task.FromResult<MatchCallUp?>(null),
        _ => throw new NotSupportedException(method),
    });
    private static object? Run(Action action) { action(); return null; }

    private VideoAnalysisReader Reader(ICurrentUser user) =>
        new(user, SquadStore, Clubs, Matches, Videos, Analyses, Heartbeats, Sheets, Options.Create(new VideoAnalysisOptions { Enabled = _enabled }), TimeProvider.System);

    public GetVideoAnalysisHandler Get(ICurrentUser user) => new(Reader(user));

    public GetVideoAnalysisStampHandler Stamp(ICurrentUser user) => new(user, SquadStore, Analyses, Heartbeats, TimeProvider.System);

    public RequestVideoAnalysisHandler Request(ICurrentUser user) => new(Reader(user), Analyses, Unit, TimeProvider.System);

    public GetVideoAnalysisCropHandler Crop(ICurrentUser user) => new(Reader(user), Analyses);

    public CancelVideoAnalysisHandler Cancel(ICurrentUser user) => new(Reader(user), Unit, TimeProvider.System);

    public GetMatchSheetHandler GetSheet(ICurrentUser user) =>
        new(user, SquadStore, Matches, Teams, Competitions, Players, PerformanceStore, TeamStatsStore, Clubs, NoCallUps, Suspensions, Sheets, TimeProvider.System);

    public RecordMatchSheetHandler Record(ICurrentUser user) =>
        new(user, Coaches, Clubs, SquadStore, Matches, Teams, Competitions, Players, PerformanceStore, TeamStatsStore,
            new MatchSheetWriter(PerformanceStore, TeamStatsStore, new OfficialSheetRatings(SquadStore, Matches, Sheets, PerformanceStore), Suspensions), Unit, NoCallUps,
            Suspensions, Sheets, TimeProvider.System);

    public ApplyVideoAnalysisHandler Apply(ICurrentUser user) =>
        new(Reader(user), user, Coaches, Clubs, Teams, Competitions, Players, PerformanceStore, TeamStatsStore,
            new MatchSheetWriter(PerformanceStore, TeamStatsStore, new OfficialSheetRatings(SquadStore, Matches, Sheets, PerformanceStore), Suspensions), Unit, NoCallUps,
            Suspensions, Sheets, TimeProvider.System);
}
