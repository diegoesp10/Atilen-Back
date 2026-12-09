using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Sanctions;
using Atilen.Application.Squads.Suspensions;
using Atilen.Application.Trainings;
using Atilen.Domain.Alerts;
using Atilen.Domain.Clubs;
using Atilen.Domain.Coaches;
using Atilen.Domain.Common;
using Atilen.Domain.Grounds;
using Atilen.Domain.Matches;
using Atilen.Domain.OfficialSheets;
using Atilen.Domain.Performances;
using Atilen.Domain.Players;
using Atilen.Domain.Sanctions;
using Atilen.Domain.Squads;
using Atilen.Domain.Teams;
using Atilen.Domain.Trainings;

namespace Atilen.Application.Tests.Trainings;

// Entrenamientos y convocatorias: los avisos de la campanita que van al jugador (va o no va convocado) y al cuerpo
// técnico y al club (un jugador falta al entrenamiento; los partidos no llevan avisos del jugador), y los jugadores
// que vienen a prueba.
internal sealed class TrainingFixture
{
    public static readonly DateTimeOffset Now = new(2026, 10, 16, 12, 0, 0, TimeSpan.Zero);

    public static readonly DateOnly Today = DateOnly.FromDateTime(Now.UtcDateTime);

    public FakeTimeProvider Clock { get; } = new(Now);
    public Club Club { get; } = Club.Register(Guid.NewGuid(), "CD Vallobín", Now);
    public Team Team { get; } = Team.Create("CD Vallobín", "VAL", null);
    public Team Rival { get; } = Team.Create("Real Titánico", "TIT", null);
    public Coach Coach { get; } = Coach.Register(Guid.NewGuid(), "Abel Pablo", Now);
    public Player PelayoAccount { get; } = Player.Register(Guid.NewGuid(), "Pelayo Fernández", Position.Forward, null, Now);
    public Player NelAccount { get; } = Player.Register(Guid.NewGuid(), "Nel Suárez", Position.Goalkeeper, null, Now);
    public Player Stranger { get; } = Player.Register(Guid.NewGuid(), "Un desconocido", Position.Midfielder, null, Now);
    public Squad Squad { get; }
    public SquadPlayer Pelayo { get; }
    public SquadPlayer Nel { get; }
    public SquadPlayer Xuan { get; }
    public Match Upcoming { get; }
    public Match Played { get; }
    public Ground LaFlorida { get; } = Ground.Create("La Florida", Now);
    public Ground Pixarra { get; } = Ground.Create("La Pixarra", Now);
    public List<Alert> Alerts { get; } = [];
    public List<MatchCallUp> CallUps { get; } = [];
    public List<TrainingSession> Trainings { get; } = [];
    public List<TrialPlayer> Trials { get; } = [];
    public List<PlayerInjury> Injuries { get; } = [];
    public List<PlayerMatchPerformance> Performances { get; } = [];
    public List<OfficialMatchSheet> Sheets { get; } = [];
    public MatchCallUp CallUp => CallUps.Single();
    // Los avisos de los jugadores; el cuerpo técnico y el club reciben además el de «faltan por convocar».
    public List<Alert> PlayerAlerts => Alerts.Where(a => a.PlayerId is not null).ToList();
    public List<Match> ExtraMatches { get; } = [];
    public FakeCommitteeStore Committee { get; } = new();
    public int Saves { get; private set; }

    public ICurrentUser CoachUser => new Account(CoachId: Coach.Id, UserId: Coach.UserId, Type: AccountType.Coach);
    public ICurrentUser PelayoUser => new Account(PlayerId: PelayoAccount.Id, UserId: PelayoAccount.UserId, Type: AccountType.Player);
    public ICurrentUser NelUser => new Account(PlayerId: NelAccount.Id, UserId: NelAccount.UserId, Type: AccountType.Player);
    public ICurrentUser StrangerUser => new Account(PlayerId: Stranger.Id, UserId: Stranger.UserId, Type: AccountType.Player);

    public TrainingFixture()
    {
        var seasonId = Guid.NewGuid();
        Club.AddTeam(Team.Id, Now);
        Squad = Squad.Create(Team.Id, seasonId, Coach.Id, Now);
        Squad.SetCallUpSize(Squad.MinCallUpSize);
        Pelayo = Squad.AddPlayer("Pelayo Fernández", Position.Forward, 9, null, Now);
        Nel = Squad.AddPlayer("Nel Suárez", Position.Goalkeeper, 1, null, Now);
        Xuan = Squad.AddPlayer("Xuan Menéndez", Position.Defender, 4, null, Now);
        Squad.LinkPlayer(Pelayo.Id, PelayoAccount.Id);
        Squad.LinkPlayer(Nel.Id, NelAccount.Id);
        Upcoming = Match.Schedule(seasonId, 2, Team.Id, Rival.Id, Now.AddDays(3), "La Florida", null);
        Played = Match.Schedule(seasonId, 1, Team.Id, Rival.Id, Now.AddDays(-4), "La Florida", null);
        Played.RecordResult(2, 1, Now.AddDays(-4).AddHours(2));
    }

    public SaveMatchCallUpHandler SaveCallUp(ICurrentUser? user = null) =>
        new(user ?? CoachUser, Squads, Coaches, Clubs, Matches, Teams, CallUpStore, Grounds, AlertStore, Unit, InjuryStore, Suspensions, Clock);

    public RespondCallUpHandler Respond(ICurrentUser user) =>
        new(user, Players, Squads, Matches, Teams, CallUpStore, Grounds, AlertStore, Unit, InjuryStore, Suspensions, Clock);

    public ListMyCallUpsHandler MyCallUps(ICurrentUser user) => new(user, Players, Squads, Matches, Teams, CallUpStore, Grounds, InjuryStore, Suspensions, Clock);

    public MarkCallUpSeenHandler MarkSeen(ICurrentUser user) => new(user, Players, Squads, Matches, Teams, CallUpStore, Grounds, Unit, Clock);

    public ResendCallUpHandler Resend(ICurrentUser? user = null) =>
        new(user ?? CoachUser, Squads, Clubs, Matches, Teams, CallUpStore, Grounds, AlertStore, Unit, InjuryStore, Suspensions, Clock);

    public GetSquadAgendaHandler Agenda(ICurrentUser user) => new(user, Squads, Clubs, TrainingStore, Matches, Teams, CallUpStore, InjuryStore, Suspensions, SheetStore, Clock);

    public PlanTrainingHandler Plan() => new(CoachUser, Squads, Coaches, Clubs, TrainingStore, ExerciseStore, AlertStore, Unit, Clock);

    public UpdateTrainingHandler Update() => new(CoachUser, Squads, Clubs, TrainingStore, TrialStore, AlertStore, Unit, InjuryStore, Clock);

    public DeleteTrainingHandler Delete() => new(CoachUser, Squads, Clubs, TrainingStore, AlertStore, InjuryStore, Unit, Clock);

    public ReportTrainingAbsenceHandler ReportAbsence(ICurrentUser user) =>
        new(user, Players, Squads, Clubs, TrainingStore, TrialStore, Teams, AlertStore, Unit, InjuryStore, Clock);

    public SetAttendanceHandler SetAttendance() => new(CoachUser, Squads, Clubs, TrainingStore, TrialStore, Unit, InjuryStore, Clock);

    public AddTrialPlayerToTrainingHandler AddTrial() => new(CoachUser, Squads, Coaches, Clubs, TrainingStore, TrialStore, Unit, InjuryStore, Clock);

    public GetTrainingHandler Get(ICurrentUser user) => new(user, Squads, Clubs, TrainingStore, TrialStore, InjuryStore, Clock);

    public GetMatchCallUpHandler GetCallUp(ICurrentUser user) => new(user, Squads, Clubs, Matches, Teams, CallUpStore, Grounds, InjuryStore, Suspensions, Clock);

    public GetMatchCallUpStampHandler GetCallUpStamp(ICurrentUser user) => new(user, Squads, Matches, CallUpStore, Clock);

    // Tarjetas en el acta interna del partido ya jugado.
    public void Book(SquadPlayer player, int yellowCards, bool redCard) =>
        Performances.Add(PlayerMatchPerformance.Record(Squad, player, Played, SquadEditor.Coach(Coach.Id),
            new PerformanceStats(true, 90, 0, 0, 0, 0, 0, 0, 0, 0, yellowCards, redCard, null), Now));

    // El acta de la federación del partido ya jugado, cerrada.
    public void CloseOfficialSheet(params OfficialLineData[] lines)
    {
        var sheet = OfficialMatchSheet.Create(Played.Id, "test", "1", null, Now);
        sheet.Apply(new OfficialSheetData(null, "CD Vallobín", "Real Titánico", 2, 1, lines, []), Now);
        Sheets.Add(sheet);
    }

    private SuspensionReader Suspensions => new(Matches, PerformanceStore, SheetStore, Committee, Teams, Clock);

    // Lo que publica el comité sobre el partido ya jugado, unos días después.
    public CommitteeResolution Sanction(string name, int matches, string reason = "Agredir a otro", string team = "CD Vallobín", int daysAfter = 2) =>
        Committee.Publish(Squad.SeasonId, Application.Trainings.CallUps.DayOf(Played.KickoffAt).AddDays(daysAfter), Played.Matchday,
            new CommitteeSanctionData(team, name, "105", reason, matches));

    public SyncSuspensionAlertsHandler SuspensionAlerts() => new(Committee, Squads, Matches, Teams, Clubs, AlertStore, Suspensions, Unit, Clock);

    public SyncCallUpRemindersHandler Reminders() => new(Matches, Squads, Teams, Clubs, CallUpStore, AlertStore, Unit, Clock);

    private IPerformanceStore PerformanceStore => Stub<IPerformanceStore>((method, args) => method switch
    {
        nameof(IPerformanceStore.GetBySquadAsync) => Task.FromResult<IReadOnlyList<PlayerMatchPerformance>>(Performances.Where(p => p.SquadId == (Guid)args![0]!).ToList()),
        _ => throw new NotSupportedException(method),
    });

    private IOfficialSheetStore SheetStore => Stub<IOfficialSheetStore>((method, args) => method switch
    {
        nameof(IOfficialSheetStore.GetAvailableLinesByMatchIdsAsync) => Task.FromResult<IReadOnlyList<OfficialMatchSheet>>(
            Sheets.Where(s => ((IEnumerable<Guid>)args![0]!).Contains(s.MatchId)).ToList()),
        nameof(IOfficialSheetStore.GetProvisionalMatchIdsAsync) => Task.FromResult<IReadOnlySet<Guid>>(
            Sheets.Where(s => s.IsProvisional && ((IEnumerable<Guid>)args![0]!).Contains(s.MatchId)).Select(s => s.MatchId).ToHashSet()),
        _ => throw new NotSupportedException(method),
    });

    public PlayerInjury Injure(SquadPlayer player, string type, string? reason, DateOnly from, DateOnly? expected = null)
    {
        var injury = PlayerInjury.Create(Squad, player, SquadEditor.Coach(Coach.Id), TestInjuryTypes.Of(type), reason, from, expected, Now);
        Injuries.Add(injury);
        return injury;
    }

    private IInjuryStore InjuryStore => Stub<IInjuryStore>((method, args) => method switch
    {
        nameof(IInjuryStore.GetBySquadAsync) => Task.FromResult<IReadOnlyList<PlayerInjury>>(Injuries.Where(i => i.SquadId == (Guid)args![0]!).ToList()),
        nameof(IInjuryStore.GetByTrainingSessionAsync) => Task.FromResult<IReadOnlyList<PlayerInjury>>(
            Injuries.Where(i => i.TrainingSessionId == (Guid)args![0]!).ToList()),
        _ => throw new NotSupportedException(method),
    });

    public PromoteTrialPlayerHandler Promote() => new(CoachUser, Squads, Clubs, TrialStore, TrainingStore, Unit, Clock);

    private ISquadStore Squads => Stub<ISquadStore>((method, args) => method switch
    {
        nameof(ISquadStore.GetByIdAsync) => Task.FromResult((Guid)args![0]! == Squad.Id ? Squad : null),
        nameof(ISquadStore.GetAccessAsync) => SquadAccessStub.For(Squad, [Club], args!),
        nameof(ISquadStore.GetByPlayerAsync) => Task.FromResult(Squad.IsMember((Guid)args![0]!) ? Squad : null),
        nameof(ISquadStore.GetBySeasonAsync) => Task.FromResult<IReadOnlyList<Squad>>((Guid)args![0]! == Squad.SeasonId ? [Squad] : []),
        nameof(ISquadStore.GetByTeamIdsAsync) when args!.Length == 3 => Task.FromResult<IReadOnlyList<Squad>>(
            ((IEnumerable<Guid>)args[0]!).Contains(Squad.TeamId) && (Guid)args[1]! == Squad.SeasonId ? [Squad] : []),
        _ => throw new NotSupportedException(method),
    });
    private IClubStore Clubs => Stub<IClubStore>((method, args) => method switch
    {
        nameof(IClubStore.GetByTeamAsync) => Task.FromResult((Guid)args![0]! == Team.Id ? Club : null),
        nameof(IClubStore.GetByUserIdAsync) => Task.FromResult((Guid)args![0]! == Club.UserId ? Club : null),
        nameof(IClubStore.GetByIdAsync) => Task.FromResult((Guid)args![0]! == Club.Id ? Club : null),
        _ => throw new NotSupportedException(method),
    });
    private ICoachStore Coaches => Stub<ICoachStore>((method, args) => method switch
    {
        nameof(ICoachStore.GetByUserIdAsync) => Task.FromResult((Guid)args![0]! == Coach.UserId ? Coach : null),
        _ => throw new NotSupportedException(method),
    });
    private IPlayerStore Players => Stub<IPlayerStore>((method, args) => method switch
    {
        nameof(IPlayerStore.GetByUserIdAsync) => Task.FromResult(new[] { PelayoAccount, NelAccount, Stranger }.FirstOrDefault(p => p.UserId == (Guid)args![0]!)),
        _ => throw new NotSupportedException(method),
    });
    private IMatchStore Matches => Stub<IMatchStore>((method, args) => method switch
    {
        nameof(IMatchStore.GetByIdAsync) => Task.FromResult((Guid)args![0]! == Upcoming.Id ? Upcoming : ExtraMatches.FirstOrDefault(m => m.Id == (Guid)args[0]!)),
        nameof(IMatchStore.GetByIdsAsync) => Task.FromResult<IReadOnlyList<Match>>([Upcoming]),
        nameof(IMatchStore.GetTeamMatchesAsync) => Task.FromResult<IReadOnlyList<Match>>([Upcoming, Played, .. ExtraMatches]),
        nameof(IMatchStore.GetScheduledKickingOffAsync) => Task.FromResult<IReadOnlyList<Match>>(new[] { Upcoming, Played }.Concat(ExtraMatches)
            .Where(m => m.Status == MatchStatus.Scheduled && m.KickoffAt > (DateTimeOffset)args![0]! && m.KickoffAt <= (DateTimeOffset)args[1]!)
            .OrderBy(m => m.KickoffAt).ToList()),
        _ => throw new NotSupportedException(method),
    });
    private ITeamStore Teams => Stub<ITeamStore>((method, args) => method switch
    {
        nameof(ITeamStore.GetByIdsAsync) => Task.FromResult<IReadOnlyList<Team>>([Team, Rival]),
        nameof(ITeamStore.GetByIdAsync) => Task.FromResult(new[] { Team, Rival }.FirstOrDefault(t => t.Id == (Guid)args![0]!)),
        _ => throw new NotSupportedException(method),
    });
    private ICallUpStore CallUpStore => Stub<ICallUpStore>((method, args) => method switch
    {
        nameof(ICallUpStore.GetByIdAsync) => Task.FromResult(CallUps.FirstOrDefault(c => c.Id == (Guid)args![0]!)),
        nameof(ICallUpStore.GetByMatchAsync) => Task.FromResult(CallUps.FirstOrDefault(c => c.SquadId == (Guid)args![0]! && c.MatchId == (Guid)args[1]!)),
        nameof(ICallUpStore.GetStampRowAsync) => Task.FromResult(CallUpStamp.Row(CallUps.FirstOrDefault(c => c.SquadId == (Guid)args![0]! && c.MatchId == (Guid)args[1]!))),
        nameof(ICallUpStore.GetPublishedBySquadAsync) => Task.FromResult<IReadOnlyList<MatchCallUp>>(CallUps.Where(c => c.IsPublished).ToList()),
        nameof(ICallUpStore.GetBySquadAsync) => Task.FromResult<IReadOnlyList<MatchCallUp>>(CallUps.ToList()),
        nameof(ICallUpStore.GetBySquadAndMatchesAsync) => Task.FromResult<IReadOnlyList<MatchCallUp>>(CallUps
            .Where(c => ((IEnumerable<Guid>)args![1]!).Contains(c.MatchId) && (!(bool)args[2]! || c.IsPublished)).ToList()),
        nameof(ICallUpStore.GetLatestSizeAsync) => Task.FromResult(CallUps.Where(c => c.Size is not null).OrderByDescending(c => c.UpdatedAt).Select(c => c.Size).FirstOrDefault()),
        nameof(ICallUpStore.Add) => Run(() => CallUps.Add((MatchCallUp)args![0]!)),
        _ => throw new NotSupportedException(method),
    });
    private IExerciseStore ExerciseStore => Stub<IExerciseStore>((method, args) => method switch
    {
        nameof(IExerciseStore.GetBySquadAsync) => Task.FromResult<IReadOnlyList<Exercise>>([]),
        _ => throw new NotSupportedException(method),
    });
    private ITrainingStore TrainingStore => Stub<ITrainingStore>((method, args) => method switch
    {
        nameof(ITrainingStore.GetByIdAsync) => Task.FromResult(Trainings.FirstOrDefault(s => s.Id == (Guid)args![0]!)),
        nameof(ITrainingStore.GetBySquadAsync) => Task.FromResult<IReadOnlyList<TrainingSession>>(
            Trainings.Where(s => s.SquadId == (Guid)args![0]! && s.StartsAt >= (DateTimeOffset)args[1]! && s.StartsAt < (DateTimeOffset)args[2]!).OrderBy(s => s.StartsAt).ToList()),
        nameof(ITrainingStore.GetByTrialPlayerAsync) => Task.FromResult<IReadOnlyList<TrainingSession>>(Trainings.Where(s => s.TrialAttendanceOf((Guid)args![0]!) is not null).ToList()),
        nameof(ITrainingStore.Add) => Run(() => Trainings.Add((TrainingSession)args![0]!)),
        nameof(ITrainingStore.Remove) => Run(() => Trainings.Remove((TrainingSession)args![0]!)),
        _ => throw new NotSupportedException(method),
    });
    private ITrialPlayerStore TrialStore => Stub<ITrialPlayerStore>((method, args) => method switch
    {
        nameof(ITrialPlayerStore.GetByIdAsync) => Task.FromResult(Trials.FirstOrDefault(t => t.Id == (Guid)args![0]!)),
        nameof(ITrialPlayerStore.GetBySquadAsync) => Task.FromResult<IReadOnlyList<TrialPlayer>>(Trials.Where(t => t.SquadId == (Guid)args![0]!).ToList()),
        nameof(ITrialPlayerStore.Add) => Run(() => Trials.Add((TrialPlayer)args![0]!)),
        _ => throw new NotSupportedException(method),
    });
    private IAlertStore AlertStore => Stub<IAlertStore>((method, args) => method switch
    {
        nameof(IAlertStore.GetByClubAsync) => Task.FromResult<IReadOnlyList<Alert>>(Alerts.Where(a => a.ClubId == (Guid)args![0]!).ToList()),
        nameof(IAlertStore.GetForAsync) => Task.FromResult<IReadOnlyList<Alert>>(Alerts.Where(a => a.IsFor((Guid?)args![0], (Guid?)args[1], (Guid?)args[2])).ToList()),
        nameof(IAlertStore.GetOpenByKeyPrefixAsync) => Task.FromResult<IReadOnlyList<Alert>>(Alerts
            .Where(a => !a.IsResolved && a.Key.StartsWith((string)args![0]!, StringComparison.Ordinal))
            .Where(a => (a.PlayerId is { } p && ((IReadOnlyCollection<Guid>)args![1]!).Contains(p))
                || (a.CoachId is { } c && ((IReadOnlyCollection<Guid>)args![2]!).Contains(c))
                || (args![3] is Guid club && a.ClubId == club))
            .ToList()),
        nameof(IAlertStore.GetAllByKeyPrefixAsync) => Task.FromResult<IReadOnlyList<Alert>>(
            Alerts.Where(a => a.Key.StartsWith((string)args![0]!, StringComparison.Ordinal)).ToList()),
        nameof(IAlertStore.Add) => Run(() => Alerts.Add((Alert)args![0]!)),
        _ => throw new NotSupportedException(method),
    });
    private IGroundStore Grounds => Stub<IGroundStore>((method, args) => method switch
    {
        nameof(IGroundStore.GetBySeasonAsync) => Task.FromResult<IReadOnlyList<SeasonGround>>(
        [
            new(LaFlorida, new Dictionary<Guid, int> { [Team.Id] = 2 }),
            new(Pixarra, new Dictionary<Guid, int> { [Rival.Id] = 3 }),
        ]),
        nameof(IGroundStore.GetByIdAsync) => Task.FromResult(new[] { LaFlorida, Pixarra }.FirstOrDefault(g => g.Id == (Guid)args![0]!)),
        nameof(IGroundStore.GetByIdsAsync) => Task.FromResult<IReadOnlyList<Ground>>(new[] { LaFlorida, Pixarra }
            .Where(g => ((IEnumerable<Guid>)args![0]!).Contains(g.Id)).ToList()),
        _ => throw new NotSupportedException(method),
    });
    private IUnitOfWork Unit => Stub<IUnitOfWork>((_, _) => Task.FromResult(++Saves));

    private static object? Run(Action action) { action(); return null; }
}
