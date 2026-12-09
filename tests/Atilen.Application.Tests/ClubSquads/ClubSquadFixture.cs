using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Videos;
using Atilen.Application.Auth;
using Atilen.Application.Clubs.ManageTeams;
using Atilen.Application.Performances;
using Atilen.Application.Squads.GetSquad;
using Atilen.Application.Squads.MatchSheet;
using Atilen.Application.Squads.Settings;
using Atilen.Application.Squads.Suspensions;
using Atilen.Application.Videos;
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

namespace Atilen.Application.Tests.ClubSquads;

// El club y las plantillas de sus equipos. Hasta el 30-11-2026 el club hacía de cuerpo técnico (de ahí el nombre que
// tenían estos tests, ClubAsStaffTests); desde entonces abre y consulta la plantilla entera, pero escribir en ella
// (acta, vídeos...) es solo del cuerpo técnico vigente.
internal sealed class ClubSquadFixture
{
    public static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    public static MatchSheetEntryInput Line(Guid squadPlayerId) =>
        new(squadPlayerId, Played: true, Started: true, MinutesPlayed: 90, Goals: 1, Assists: 0, Shots: 2, ShotsOnTarget: 1,
            KeyPasses: 0, Tackles: 1, Interceptions: 0, Saves: 0, YellowCards: 0, RedCard: false, Notes: null);

    public Club Club { get; } = Club.Register(Guid.NewGuid(), "CD Vallobín", Now);
    public Coach Coach { get; } = Coach.Register(Guid.NewGuid(), "Abel Pablo", Now);
    public List<Club> OtherClubs { get; } = [];
    public Team Team { get; } = Team.Create("CD Vallobín", "VAL", null);
    public Team Rival { get; } = Team.Create("Real Titánico", "TIT", null);
    public Competition Competition { get; } = Competition.Create("Liga", "Primera", CompetitionLevel.Regional, 1, null, "Asturias", null);
    public Match Played { get; }
    public Match Upcoming { get; }
    public List<Squad> Squads { get; } = [];
    public Squad Squad => Squads.Single();
    public List<PlayerMatchPerformance> Performances { get; } = [];
    public List<MatchCallUp> CallUps { get; } = [];
    public List<Match> Earlier { get; } = [];
    public User ClubUser => new(ClubId: Club.Id, UserId: Club.UserId);
    public User CoachUser => new(CoachId: Coach.Id, UserId: Coach.UserId);
    public int Saves { get; private set; }
    private readonly Season _season;
    private readonly RosterEntry _rosterEntry;
    private readonly List<RosterEntry> _roster = [];

    public ClubSquadFixture(bool withSquad = true, bool publishedTwice = false)
    {
        _season = Competition.AddSeason("2026/2027", new(2026, 8, 1), new(2027, 6, 30), null);
        Competition.MarkCurrent(_season.Id);
        Club.AddTeam(Team.Id, Now);
        _rosterEntry = RosterEntry.Create(Team.Id, _season.Id, "Pelayo Fernández", Position.Forward, null, Now);
        _roster.Add(_rosterEntry);
        if (publishedTwice)
            _roster.Add(RosterEntry.Create(Team.Id, _season.Id, "Pelayo Fernández", null, null, Now));
        Played = Match.Schedule(_season.Id, 1, Team.Id, Rival.Id, Now.AddDays(-2), null, null);
        Played.RecordResult(2, 1, Now.AddDays(-2).AddHours(2));
        Upcoming = Match.Schedule(_season.Id, 2, Team.Id, Rival.Id, Now.AddDays(3), null, null);

        if (withSquad)
        {
            var squad = Squad.Open(Team.Id, _season.Id, Now);
            squad.AddPlayer(_rosterEntry.FullName, _rosterEntry.Position, 9, _rosterEntry.Id, Now);
            squad.AddStaff(Coach.Id, StaffRole.HeadCoach, Now);
            Squads.Add(squad);
        }
    }

    private ISquadStore SquadStore => Stub<ISquadStore>((method, args) => method switch
    {
        nameof(ISquadStore.GetByIdAsync) => Task.FromResult(Squads.FirstOrDefault(s => s.Id == (Guid)args![0]!)),
        nameof(ISquadStore.GetByTeamAndSeasonAsync) => Task.FromResult(Squads.FirstOrDefault(s => s.TeamId == (Guid)args![0]! && s.SeasonId == (Guid)args[1]!)),
        nameof(ISquadStore.Add) => Run(() => Squads.Add((Squad)args![0]!)),
        nameof(ISquadStore.GetAccessAsync) => SquadAccessStub.For(Squad, OtherClubs.Append(Club), args!),
        nameof(ISquadStore.GetStampRowAsync) => SquadStampStub.For(Squad, args!),
        _ => throw new NotSupportedException(method),
    });
    private IClubStore Clubs => Stub<IClubStore>((_, args) =>
        Task.FromResult(OtherClubs.Append(Club).FirstOrDefault(c => c.Id == (Guid)args![0]! || c.UserId == (Guid)args[0]!)));
    private ICoachStore Coaches => Stub<ICoachStore>((method, args) => method switch
    {
        nameof(ICoachStore.GetByUserIdAsync) => Task.FromResult((Guid)args![0]! == Coach.UserId ? Coach : null),
        nameof(ICoachStore.GetByIdAsync) => Task.FromResult((Guid)args![0]! == Coach.Id ? Coach : null),
        nameof(ICoachStore.GetByIdsAsync) => Task.FromResult<IReadOnlyList<Coach>>(((IEnumerable<Guid>)args![0]!).Contains(Coach.Id) ? [Coach] : []),
        _ => throw new NotSupportedException(method),
    });
    private IInjuryStore Injuries => Stub<IInjuryStore>((method, _) => method switch
    {
        nameof(IInjuryStore.GetBySquadAsync) => Task.FromResult<IReadOnlyList<PlayerInjury>>([]),
        _ => throw new NotSupportedException(method),
    });
    private IMatchStore Matches => Stub<IMatchStore>((method, args) => method switch
    {
        nameof(IMatchStore.GetByIdAsync) => Task.FromResult(new[] { Played, Upcoming }.Concat(Earlier).FirstOrDefault(m => m.Id == (Guid)args![0]!)),
        nameof(IMatchStore.GetTeamMatchesAsync) => Task.FromResult<IReadOnlyList<Match>>([.. Earlier, Played, Upcoming]),
        _ => throw new NotSupportedException(method),
    });
    private ITeamStore Teams => Stub<ITeamStore>((method, args) => method switch
    {
        nameof(ITeamStore.GetRosterAsync) => Task.FromResult<IReadOnlyList<RosterEntry>>(_roster),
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
    private static ITeamMatchStatsStore TeamStats => Stub<ITeamMatchStatsStore>((_, _) => Task.FromResult<TeamMatchStats?>(null));
    private IUnitOfWork Unit => Stub<IUnitOfWork>((_, _) => Task.FromResult(++Saves));
    private ICallUpStore CallUpStore => Stub<ICallUpStore>((method, args) => method switch
    {
        nameof(ICallUpStore.GetByMatchAsync) => Task.FromResult(CallUps.FirstOrDefault(c => c.SquadId == (Guid)args![0]! && c.MatchId == (Guid)args[1]!)),
        _ => throw new NotSupportedException(method),
    });
    private IOfficialSheetStore NoSheets => Stub<IOfficialSheetStore>((method, _) => method switch
    {
        nameof(IOfficialSheetStore.GetByMatchAsync) => Task.FromResult<OfficialMatchSheet?>(null),
        nameof(IOfficialSheetStore.GetAvailableLinesByMatchIdsAsync) => Task.FromResult<IReadOnlyList<OfficialMatchSheet>>([]),
        _ => throw new NotSupportedException(method),
    });
    private SuspensionReader Suspensions => new(Matches, PerformanceStore, NoSheets, new FakeCommitteeStore(), Teams, TimeProvider.System);
    private static object? Run(Action action) { action(); return null; }

    public OpenClubSquadHandler Open()
    {
        var licenses = Stub<Licensing.ILicenseGate>((method, _) => throw new NotSupportedException(method));
        var appointments = Stub<ICoachAppointmentStore>((method, _) => throw new NotSupportedException(method));
        var stores = new AccountStores(Players, Coaches, Clubs, appointments, SquadStore, Teams, Competitions, licenses, TimeProvider.System, new NoSeasons());
        return new OpenClubSquadHandler(ClubUser, stores, Matches, Unit);
    }

    public RecordMatchSheetHandler Record(ICurrentUser user) =>
        new(user, Coaches, Clubs, SquadStore, Matches, Teams, Competitions, Players, PerformanceStore, TeamStats,
            new MatchSheetWriter(PerformanceStore, TeamStats, new OfficialSheetRatings(SquadStore, Matches, NoSheets, PerformanceStore), Suspensions), Unit, CallUpStore,
            Suspensions, NoSheets, TimeProvider.System);

    public GetMatchSheetHandler Sheet(ICurrentUser user) =>
        new(user, SquadStore, Matches, Teams, Competitions, Players, PerformanceStore, TeamStats, Clubs, CallUpStore, Suspensions, NoSheets, TimeProvider.System);

    public GetSquadHandler GetSquad(ICurrentUser user) =>
        new(user, SquadStore, Coaches, Players, Teams, Competitions, Injuries, Clubs, TimeProvider.System);

    public GetSquadStampHandler GetSquadStamp(ICurrentUser user) => new(user, SquadStore, TimeProvider.System);

    public SetSquadVisibilityHandler SetVisibility(ICurrentUser user) =>
        new(user, SquadStore, Coaches, Players, Teams, Competitions, Injuries, Clubs, Unit, TimeProvider.System);

    // Otro miembro vigente del cuerpo técnico de la plantilla, con ese rol, y su cuenta.
    public User AddStaff(StaffRole role)
    {
        var member = Coach.Register(Guid.NewGuid(), $"Técnico {role}", Now);
        Squad.AddStaff(member.Id, role, Now);
        return new User(CoachId: member.Id, UserId: member.UserId);
    }

    public BeginVideoUploadHandler BeginUpload(ICurrentUser user)
    {
        var space = new ClubVideoSpace(
            Stub<IMatchVideoStore>((method, _) => throw new NotSupportedException(method)),
            Stub<IVideoUploadStore>((method, _) => throw new NotSupportedException(method)),
            Stub<Domain.Highlights.IHighlightClipStore>((method, _) => throw new NotSupportedException(method)),
            Teams,
            Stub<Licensing.ILicensingCatalog>((method, _) => throw new NotSupportedException(method)),
            TimeProvider.System);
        var storageAlerts = new VideoStorageAlerts(
            Stub<Domain.Alerts.IAlertStore>((method, _) => throw new NotSupportedException(method)), space, Clubs,
            Stub<Domain.Licensing.ILicenseStore>((method, _) => throw new NotSupportedException(method)), TimeProvider.System);
        return new(user, Coaches, Clubs, SquadStore, Matches, Teams,
            Stub<IMatchVideoStore>((method, _) => throw new NotSupportedException(method)),
            Stub<IVideoUploadStore>((method, _) => throw new NotSupportedException(method)),
            Stub<IVideoStorage>((method, _) => throw new NotSupportedException(method)),
            Stub<Licensing.ILicenseGate>((method, _) => throw new NotSupportedException(method)),
            space, storageAlerts, Microsoft.Extensions.Options.Options.Create(new VideoOptions()), Unit, TimeProvider.System);
    }
}
