using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Videos;
using Atilen.Application.Audit;
using Atilen.Application.Licensing;
using Atilen.Application.Passes;
using Atilen.Domain.Alerts;
using Atilen.Domain.Clubs;
using Atilen.Domain.Coaches;
using Atilen.Domain.Common;
using Atilen.Domain.Competitions;
using Atilen.Domain.Licensing;
using Atilen.Domain.Matches;
using Atilen.Domain.Passes;
using Atilen.Domain.Performances;
using Atilen.Domain.Players;
using Atilen.Domain.Squads;
using Atilen.Domain.Teams;
using Atilen.Domain.Videos;
using Microsoft.Extensions.Options;

namespace Atilen.Application.Tests.Passes;

// «Mis pases»: lo que cada cuenta tiene por canjear, los pases que ha dado (el técnico, los suyos; el club, todos los de
// sus equipos) y de qué partidos puede darlos desde ahí, con las mismas reglas que la pestaña «Pases» del acta interna.
internal sealed class MyPassesFixture
{
    public static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    public Club Club { get; }
    public Club RivalClub { get; }
    public Team Team { get; } = Team.Create("CD Vallobín", "VAL", null);
    public Team Rival { get; } = Team.Create("Real Titánico", "TIT", null);
    public Competition Competition { get; } = Competition.Create("Liga", "Primera", CompetitionLevel.Regional, 1, null, "Asturias", null);
    public Match Played { get; }
    public Match Earlier { get; }
    public Match Upcoming { get; }
    public Squad Squad { get; }
    public Squad RivalSquad { get; }
    public Guid CoachId { get; }
    public Guid OtherCoachId { get; }
    public RecordedAudit Audit { get; } = new();
    public User CoachUser { get; }
    public User AssistantUser { get; }
    public User ClubUser { get; }
    public User RivalClubUser { get; }
    public MatchPass ByCoachRedeemed { get; }
    public MatchPass ByCoachPending { get; }
    public MatchPass ByOtherCoach { get; }
    public MatchPass ByClubPaid { get; }
    public MatchPass RivalPass { get; }
    public Team TeamB { get; } = Team.Create("CD Vallobín B", "VAB", null);

    // Pelayo, de la plantilla del partido; Rubén, del rival. Los dos con cuenta.
    public Player Member { get; }
    public Player RivalPlayer { get; }

    // Ana, técnica del rival con perfil (canjeó su nombramiento); Pedro, sin perfil ni trato; el analista canjeó un pase
    // del técnico.
    public Coach Scout { get; }
    public Coach NoProfile { get; }
    public Coach Analyst { get; }
    public List<MatchPass> Added { get; } = [];
    public List<MatchPassRequest> Requests { get; } = [];
    public List<Alert> Alerts { get; } = [];
    private readonly List<MatchPass> _passes = [];
    private readonly List<PlayerMatchPerformance> _performances = [];
    private readonly List<MatchVideo> _videos = [];
    private readonly List<Coach> _coaches = [];
    private readonly List<Player> _players = [];
    private readonly List<Squad> _squads = [];
    private readonly List<CoachAppointment> _appointments = [];
    private readonly Guid _seasonId;

    public MyPassesFixture()
    {
        var coach = Coach.Register(Guid.NewGuid(), "Iván Prieto", Now);
        var otherCoach = Coach.Register(Guid.NewGuid(), "Marta Blanco", Now);
        Scout = Coach.Register(Guid.NewGuid(), "Ana Ojeda", Now);
        NoProfile = Coach.Register(Guid.NewGuid(), "Pedro Sinperfil", Now);
        Analyst = Coach.Register(Guid.NewGuid(), "Analista Llanes", Now);
        _coaches.AddRange([coach, otherCoach, Scout, NoProfile, Analyst]);
        CoachId = coach.Id;
        OtherCoachId = otherCoach.Id;
        ClubUser = new User(AccountType.Club);
        RivalClubUser = new User(AccountType.Club);
        Club = Club.Register(ClubUser.UserId!.Value, "CD Vallobín", Now);
        RivalClub = Club.Register(RivalClubUser.UserId!.Value, "Real Titánico", Now);
        ClubUser = ClubUser with { ClubId = Club.Id };
        RivalClubUser = RivalClubUser with { ClubId = RivalClub.Id };
        CoachUser = new User(AccountType.Coach, CoachId: CoachId);
        AssistantUser = new User(AccountType.Coach, CoachId: OtherCoachId) { UserId = otherCoach.UserId };
        Club.AddTeam(Team.Id, Now);
        RivalClub.AddTeam(Rival.Id, Now);

        var season = Competition.AddSeason("2026/2027", new(2026, 8, 1), new(2027, 6, 30), null);
        Competition.MarkCurrent(season.Id);
        _seasonId = season.Id;
        Earlier = Match.Schedule(season.Id, 1, Rival.Id, Team.Id, Now.AddDays(-9), null, null);
        Earlier.RecordResult(0, 0, Now.AddDays(-9).AddHours(2));
        Played = Match.Schedule(season.Id, 2, Team.Id, Rival.Id, Now.AddDays(-2), null, null);
        Played.RecordResult(2, 1, Now.AddDays(-2).AddHours(2));
        Upcoming = Match.Schedule(season.Id, 3, Rival.Id, Team.Id, Now.AddDays(5), null, null);

        Squad = Squad.Open(Team.Id, season.Id, Now.AddDays(-30));
        var forward = Squad.AddPlayer("Pelayo Fernández", Position.Forward, null, null, Now.AddDays(-30));
        Squad.AddStaff(CoachId, StaffRole.HeadCoach, Now.AddDays(-30));
        Squad.AddStaff(OtherCoachId, StaffRole.AssistantCoach, Now.AddDays(-30));
        _performances.Add(PlayerMatchPerformance.Record(Squad, forward, Played, SquadEditor.Coach(CoachId),
            new(true, 90, 1, 0, 2, 1, 0, 0, 0, 0, 0, false, null), Now));
        _videos.Add(MatchVideo.Upload(Squad.Id, Team.Id, Earlier.Id, season.Id, CoachId, VideoPart.Full, "Partido", "partido.mp4",
            "video/mp4", 10_000, "videos/partido.mp4", Now));
        RivalSquad = Squad.Open(Rival.Id, season.Id, Now.AddDays(-30));
        RivalSquad.AddStaff(Guid.NewGuid(), StaffRole.HeadCoach, Now.AddDays(-30));
        _squads.AddRange([Squad, RivalSquad]);

        Member = AddPlayer("Pelayo Fernández");
        Squad.LinkPlayer(forward.Id, Member.Id);
        RivalPlayer = AddPlayer("Rubén Cuesta");
        RivalSquad.LinkPlayer(RivalSquad.AddPlayer("Rubén Cuesta", Position.Defender, null, null, Now.AddDays(-30)).Id, RivalPlayer.Id);

        var today = Squad.Today(Now);
        _appointments.AddRange([
            Appointment(RivalClub, Rival, Scout, today),
            Appointment(Club, Team, coach, today),
            Appointment(Club, Team, otherCoach, today)]);

        ByCoachRedeemed = Give(Squad, Played, Club, coachId: CoachId, price: 0, at: Now.AddDays(-2));
        ByCoachRedeemed.Redeem(Analyst.UserId, "Analista del Llanes (técnico)", Now.AddDays(-1));
        ByCoachPending = Give(Squad, Played, Club, coachId: CoachId, price: 0, at: Now.AddHours(-5));
        ByOtherCoach = Give(Squad, Earlier, Club, coachId: OtherCoachId, price: 0, at: Now.AddDays(-8));
        ByClubPaid = Give(Squad, Played, Club, coachId: null, price: 500, at: Now.AddHours(-1));
        ByClubPaid.Redeem(Guid.NewGuid(), "Real Titánico", Now.AddMinutes(-30));
        RivalPass = Give(RivalSquad, Played, RivalClub, coachId: null, price: 0, at: Now.AddHours(-3));
    }

    // Uno de una solicitud aprobada: solo lo puede canjear esa cuenta.
    public MatchPass GiveTo(User user, int price, DateTimeOffset at)
    {
        var pass = MatchPass.Create(Squad.Id, Squad.TeamId, Played.Id, Club.Id, true, false, false, price, "EUR", "Para quien lo pidió",
            null, Club.Id, at, TimeSpan.FromDays(30), user.UserId, Guid.NewGuid());
        _passes.Add(pass);
        return pass;
    }

    private MatchPass Give(Squad squad, Match match, Club club, Guid? coachId, int price, DateTimeOffset at)
    {
        var pass = MatchPass.Create(squad.Id, squad.TeamId, match.Id, club.Id, true, false, false, price, "EUR", null,
            coachId, coachId is null ? club.Id : null, at, TimeSpan.FromDays(30));
        _passes.Add(pass);
        return pass;
    }

    // Otra plantilla del club, la del filial, con el mismo técnico y una jugadora con cuenta.
    public Player AddSquadB()
    {
        Club.AddTeam(TeamB.Id, Now);
        var squadB = Squad.Open(TeamB.Id, _seasonId, Now.AddDays(-30));
        squadB.AddStaff(CoachId, StaffRole.HeadCoach, Now.AddDays(-30));
        var lucia = AddPlayer("Lucía Prado");
        squadB.LinkPlayer(squadB.AddPlayer("Lucía Prado", Position.Midfielder, null, null, Now.AddDays(-30)).Id, lucia.Id);
        _squads.Add(squadB);
        return lucia;
    }

    public Player AddPlayer(string name)
    {
        var player = Player.Register(Guid.NewGuid(), name, Position.Midfielder, null, Now);
        _players.Add(player);
        return player;
    }

    private static CoachAppointment Appointment(Club club, Team team, Coach coach, DateOnly today)
    {
        var appointment = CoachAppointment.Create(club.Id, team.Id, Guid.NewGuid(), coach.DisplayName, null, StaffRole.HeadCoach,
            today.AddDays(-30), today.AddDays(200), Now.AddDays(-30));
        appointment.Redeem(coach.Id, Now.AddDays(-29));
        return appointment;
    }

    public async Task<MatchPassDto> Create(ICurrentUser user, Match match, bool sheet, bool video = false) =>
        await Build<CreateMatchPassHandler>(user).Handle(new(Squad.Id, match.Id, sheet, video, false, 0, null), default);

    public Task<MatchPassesDto> List(ICurrentUser user) =>
        Handle<ListMatchPassesHandler, ListMatchPassesQuery, MatchPassesDto>(user, new(Squad.Id, Played.Id));

    public Task<IReadOnlyList<PassRecipientDto>> Search(ICurrentUser user, string q) =>
        Handle<SearchPassRecipientsHandler, SearchPassRecipientsQuery, IReadOnlyList<PassRecipientDto>>(user, new(Squad.Id, q));

    public Task<MatchPassDto> Send(ICurrentUser user, PassRecipientKind kind, Guid id) =>
        Build<CreateMatchPassHandler>(user).Handle(new(Squad.Id, Played.Id, true, false, false, 0, null, new PassRecipientRef(kind, id)), default);

    public Task<MyPassDto> Redeem(ICurrentUser user, string code) =>
        Build<RedeemPassHandler>(user).Handle(new RedeemPassCommand(code), default);

    public Task<PassPreviewDto> Preview(ICurrentUser user, string code) =>
        Handle<GetPassByCodeHandler, GetPassByCodeQuery, PassPreviewDto>(user, new GetPassByCodeQuery(code));

    public Task<MatchPassesDto> Revoke(ICurrentUser user, Guid passId) =>
        Build<RevokeMatchPassHandler>(user).Handle(new RevokeMatchPassCommand(Squad.Id, Played.Id, passId), default);

    public Task<TResult> Handle<THandler, TQuery, TResult>(ICurrentUser user, TQuery query)
        where THandler : Abstractions.Messaging.IQueryHandler<TQuery, TResult>
        where TQuery : Abstractions.Messaging.IQuery<TResult> =>
        Build<THandler>(user).Handle(query, default);

    // Cada dependencia por su tipo, como en las demás pruebas de los pases: una nueva que falte aquí hace fallar la
    // prueba al montarla.
    private THandler Build<THandler>(ICurrentUser user)
    {
        var squads = _squads;
        var clubs = new[] { Club, RivalClub };
        var matches = new[] { Played, Earlier, Upcoming };
        var teams = new[] { Team, Rival, TeamB };
        var services = new Dictionary<Type, object>
        {
            [typeof(ICurrentUser)] = user,
            [typeof(IMatchPassStore)] = Stub<IMatchPassStore>((method, args) => method switch
            {
                nameof(IMatchPassStore.GetByIdAsync) => Task.FromResult(_passes.FirstOrDefault(p => p.Id == (Guid)args![0]!)),
                nameof(IMatchPassStore.GetByCodeAsync) => Task.FromResult(_passes.FirstOrDefault(p => p.Code == (string)args![0]!)),
                nameof(IMatchPassStore.GetBySquadMatchAsync) => Task.FromResult<IReadOnlyList<MatchPass>>(
                    _passes.Where(p => p.SquadId == (Guid)args![0]! && p.MatchId == (Guid)args[1]!).ToList()),
                nameof(IMatchPassStore.GetCreatedByCoachAsync) => Task.FromResult<IReadOnlyList<MatchPass>>(_passes.Where(p => p.CreatedByCoachId == (Guid)args![0]!).ToList()),
                nameof(IMatchPassStore.GetByClubAsync) => Task.FromResult<IReadOnlyList<MatchPass>>(_passes.Where(p => p.ClubId == (Guid)args![0]!).ToList()),
                nameof(IMatchPassStore.GetForUserAsync) => Task.FromResult<IReadOnlyList<MatchPass>>(_passes.Where(p => p.ForUserId == (Guid)args![0]!).ToList()),
                nameof(IMatchPassStore.GetRedeemedByAsync) => Task.FromResult<IReadOnlyList<MatchPass>>(_passes.Where(p => p.RedeemedByUserId == (Guid)args![0]!).ToList()),
                nameof(IMatchPassStore.GetByIdsAsync) => Task.FromResult<IReadOnlyList<MatchPass>>(_passes.Where(p => ((IEnumerable<Guid>)args![0]!).Contains(p.Id)).ToList()),
                nameof(IMatchPassStore.Add) => Record((MatchPass)args![0]!),
                _ => throw new NotSupportedException(method),
            }),
            [typeof(ISquadStore)] = Stub<ISquadStore>((method, args) => method switch
            {
                nameof(ISquadStore.GetByIdAsync) => Task.FromResult(squads.FirstOrDefault(s => s.Id == (Guid)args![0]!)),
                nameof(ISquadStore.GetByIdsAsync) => Task.FromResult<IReadOnlyList<Squad>>(squads.Where(s => ((IEnumerable<Guid>)args![0]!).Contains(s.Id)).ToList()),
                nameof(ISquadStore.GetByCoachAsync) => Task.FromResult<IReadOnlyList<Squad>>(squads.Where(s => s.IsStaff((Guid)args![0]!, (DateOnly)args[1]!)).ToList()),
                nameof(ISquadStore.GetRefsByCoachAsync) => Task.FromResult<IReadOnlyList<SquadRef>>(squads.Where(s => s.IsStaff((Guid)args![0]!, (DateOnly)args[1]!))
                    .Select(s => new SquadRef(s.Id, s.TeamId, s.SeasonId, s.Visibility)).ToList()),
                nameof(ISquadStore.GetByTeamIdsAsync) => Task.FromResult<IReadOnlyList<Squad>>(squads.Where(s => ((IEnumerable<Guid>)args![0]!).Contains(s.TeamId)).ToList()),
                _ => throw new NotSupportedException(method),
            }),
            [typeof(IClubStore)] = Stub<IClubStore>((method, args) => method switch
            {
                nameof(IClubStore.GetByIdAsync) => Task.FromResult(clubs.FirstOrDefault(c => c.Id == (Guid)args![0]!)),
                nameof(IClubStore.GetByIdsAsync) => Task.FromResult<IReadOnlyList<Club>>(clubs.Where(c => ((IEnumerable<Guid>)args![0]!).Contains(c.Id)).ToList()),
                nameof(IClubStore.GetAllAsync) => Task.FromResult<IReadOnlyList<Club>>(clubs),
                nameof(IClubStore.GetByUserIdAsync) => Task.FromResult(clubs.FirstOrDefault(c => c.UserId == (Guid)args![0]!)),
                nameof(IClubStore.GetByUserIdsAsync) => Task.FromResult<IReadOnlyList<Club>>(clubs.Where(c => ((IEnumerable<Guid>)args![0]!).Contains(c.UserId)).ToList()),
                nameof(IClubStore.GetByTeamAsync) => Task.FromResult(clubs.FirstOrDefault(c => c.Manages((Guid)args![0]!))),
                _ => throw new NotSupportedException(method),
            }),
            [typeof(ICoachStore)] = Stub<ICoachStore>((method, args) => method switch
            {
                nameof(ICoachStore.GetByIdAsync) => Task.FromResult(_coaches.FirstOrDefault(c => c.Id == (Guid)args![0]!)),
                nameof(ICoachStore.GetByIdsAsync) => Task.FromResult<IReadOnlyList<Coach>>(_coaches.Where(c => ((IEnumerable<Guid>)args![0]!).Contains(c.Id)).ToList()),
                nameof(ICoachStore.GetByUserIdAsync) => Task.FromResult(_coaches.FirstOrDefault(c => c.UserId == (Guid)args![0]!)),
                nameof(ICoachStore.GetByUserIdsAsync) => Task.FromResult<IReadOnlyList<Coach>>(_coaches.Where(c => ((IEnumerable<Guid>)args![0]!).Contains(c.UserId)).ToList()),
                _ => throw new NotSupportedException(method),
            }),
            [typeof(IPlayerStore)] = Stub<IPlayerStore>((method, args) => method switch
            {
                nameof(IPlayerStore.GetByIdsAsync) => Task.FromResult<IReadOnlyList<Player>>(_players.Where(p => ((IEnumerable<Guid>)args![0]!).Contains(p.Id)).ToList()),
                nameof(IPlayerStore.GetByUserIdAsync) => Task.FromResult(_players.FirstOrDefault(p => p.UserId == (Guid)args![0]!)),
                nameof(IPlayerStore.GetByUserIdsAsync) => Task.FromResult<IReadOnlyList<Player>>(_players.Where(p => ((IEnumerable<Guid>)args![0]!).Contains(p.UserId)).ToList()),
                _ => throw new NotSupportedException(method),
            }),
            [typeof(ICoachAppointmentStore)] = Stub<ICoachAppointmentStore>((method, _) => method switch
            {
                nameof(ICoachAppointmentStore.GetRedeemedAsync) => Task.FromResult<IReadOnlyList<CoachAppointment>>(
                    _appointments.Where(a => a.CoachId != null && (a.RevokedAt == null || a.RevokedAt > a.RedeemedAt)).ToList()),
                _ => throw new NotSupportedException(method),
            }),
            [typeof(IAlertStore)] = Stub<IAlertStore>((method, args) => method switch
            {
                nameof(IAlertStore.Add) => RecordAlert((Alert)args![0]!),
                nameof(IAlertStore.GetAllByKeyPrefixAsync) => Task.FromResult<IReadOnlyList<Alert>>(
                    Alerts.Where(a => a.Key.StartsWith((string)args![0]!, StringComparison.Ordinal)).ToList()),
                _ => throw new NotSupportedException(method),
            }),
            [typeof(ILicenseGate)] = Stub<ILicenseGate>((method, _) => method switch
            {
                nameof(ILicenseGate.StatusForTeamAsync) => Task.FromResult(LicenseStatus.Active),
                _ => throw new NotSupportedException(method),
            }),
            [typeof(IPaymentGateway)] = Stub<IPaymentGateway>((method, _) => throw new NotSupportedException(method)),
            [typeof(IPassSaleStore)] = Stub<IPassSaleStore>((method, _) => throw new NotSupportedException(method)),
            [typeof(IPassTransactionStore)] = Stub<IPassTransactionStore>((method, _) => throw new NotSupportedException(method)),
            [typeof(IMatchStore)] = Stub<IMatchStore>((method, args) => method switch
            {
                nameof(IMatchStore.GetByIdAsync) => Task.FromResult(matches.FirstOrDefault(m => m.Id == (Guid)args![0]!)),
                nameof(IMatchStore.GetByIdsAsync) => Task.FromResult<IReadOnlyList<Match>>(matches.Where(m => ((IEnumerable<Guid>)args![0]!).Contains(m.Id)).ToList()),
                nameof(IMatchStore.GetTeamMatchesAsync) => Task.FromResult<IReadOnlyList<Match>>(matches.Where(m => m.SeasonId == (Guid)args![0]! && m.Involves((Guid)args[1]!)).ToList()),
                _ => throw new NotSupportedException(method),
            }),
            [typeof(ITeamStore)] = Stub<ITeamStore>((method, args) => method switch
            {
                nameof(ITeamStore.GetByIdsAsync) => Task.FromResult<IReadOnlyList<Team>>(teams.Where(t => ((IEnumerable<Guid>)args![0]!).Contains(t.Id)).ToList()),
                _ => throw new NotSupportedException(method),
            }),
            [typeof(ICompetitionStore)] = Stub<ICompetitionStore>((method, _) => method switch
            {
                nameof(ICompetitionStore.GetBySeasonIdsAsync) => Task.FromResult<IReadOnlyList<Competition>>([Competition]),
                _ => throw new NotSupportedException(method),
            }),
            [typeof(IPerformanceStore)] = Stub<IPerformanceStore>((method, args) => method switch
            {
                nameof(IPerformanceStore.GetBySquadAsync) => Task.FromResult<IReadOnlyList<PlayerMatchPerformance>>(_performances.Where(p => p.SquadId == (Guid)args![0]!).ToList()),
                nameof(IPerformanceStore.GetBySquadAndMatchAsync) => Task.FromResult<IReadOnlyList<PlayerMatchPerformance>>(
                    _performances.Where(p => p.SquadId == (Guid)args![0]! && p.MatchId == (Guid)args[1]!).ToList()),
                _ => throw new NotSupportedException(method),
            }),
            [typeof(IMatchVideoStore)] = Stub<IMatchVideoStore>((method, args) => method switch
            {
                nameof(IMatchVideoStore.GetBySquadsAsync) => Task.FromResult<IReadOnlyList<MatchVideo>>(_videos.Where(v => ((IEnumerable<Guid>)args![0]!).Contains(v.SquadId)).ToList()),
                nameof(IMatchVideoStore.GetByMatchAsync) => Task.FromResult<IReadOnlyList<MatchVideo>>(_videos.Where(v => v.MatchId == (Guid)args![0]!).ToList()),
                _ => throw new NotSupportedException(method),
            }),
            [typeof(IMatchPassRequestStore)] = Stub<IMatchPassRequestStore>((method, args) => method switch
            {
                nameof(IMatchPassRequestStore.GetByRequesterAsync) => Task.FromResult<IReadOnlyList<MatchPassRequest>>(Requests.Where(r => r.RequesterUserId == (Guid)args![0]!).ToList()),
                nameof(IMatchPassRequestStore.GetByClubAsync) => Task.FromResult<IReadOnlyList<MatchPassRequest>>(Requests.Where(r => r.ClubId == (Guid)args![0]!).ToList()),
                _ => throw new NotSupportedException(method),
            }),
            [typeof(IMatchPassPriceStore)] = Stub<IMatchPassPriceStore>((method, _) => method switch
            {
                nameof(IMatchPassPriceStore.GetAsync) => Task.FromResult<MatchPassPrice?>(null),
                _ => throw new NotSupportedException(method),
            }),
            [typeof(IClubPayoutAccountStore)] = Stub<IClubPayoutAccountStore>((method, _) => method switch
            {
                nameof(IClubPayoutAccountStore.GetByClubAsync) => Task.FromResult<ClubPayoutAccount?>(null),
                _ => throw new NotSupportedException(method),
            }),
            [typeof(IUnitOfWork)] = Stub<IUnitOfWork>((method, _) => method switch
            {
                nameof(IUnitOfWork.SaveChangesAsync) => Task.FromResult(1),
                _ => throw new NotSupportedException(method),
            }),
            [typeof(IOptions<PassOptions>)] = Options.Create(new PassOptions()),
            [typeof(TimeProvider)] = TimeProvider.System,
            [typeof(IAuditLog)] = Audit,
        };

        var constructor = typeof(THandler).GetConstructors().Single();
        return (THandler)constructor.Invoke(constructor.GetParameters().Select(p => services[p.ParameterType]).ToArray());
    }

    private object? Record(MatchPass pass)
    {
        Added.Add(pass);
        _passes.Add(pass);
        return null;
    }

    private object? RecordAlert(Alert alert)
    {
        Alerts.Add(alert);
        return null;
    }
}
