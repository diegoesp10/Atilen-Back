using Atilen.Application.Passes;
using Atilen.Domain.Alerts;
using Atilen.Domain.Clubs;
using Atilen.Domain.Coaches;
using Atilen.Domain.Common;
using Atilen.Domain.Competitions;
using Atilen.Domain.Matches;
using Atilen.Domain.Passes;
using Atilen.Domain.Performances;
using Atilen.Domain.Players;
using Atilen.Domain.Squads;
using Atilen.Domain.Teams;
using Atilen.Domain.Videos;
using Microsoft.Extensions.Options;
using static Atilen.Application.Tests.IndependentAccounts.IndependentAccountTestBase;

namespace Atilen.Application.Tests.IndependentAccounts;

// Un partido jugado del CD Vallobín con su acta interna, y la cuenta de su club, que contesta las solicitudes.
internal sealed class PassScene
{
    private readonly Account _manager;
    private readonly Club _club = Club.Register(Guid.NewGuid(), "CD Vallobín", Now);
    private readonly Team _home = Team.Create("CD Vallobín", "VAL", null);
    private readonly Team _away = Team.Create("Real Titánico", "TIT", null);
    private readonly Match _match;
    private readonly Squad _squad;
    private readonly PlayerMatchPerformance _line;

    public List<Player> Players { get; } = [];
    public List<Coach> Coaches { get; } = [];
    public List<Club> OtherClubs { get; } = [];
    public List<Alert> Alerts { get; } = [];
    public RecordedAudit Audit { get; } = new();

    public PassScene()
    {
        var competition = Competition.Create("Liga", "Primera", CompetitionLevel.Regional, 1, null, "Asturias", null);
        var season = competition.AddSeason("2026/2027", new(2026, 8, 1), new(2027, 6, 30), null);
        _club.AddTeam(_home.Id, Now);
        _match = Match.Schedule(season.Id, 2, _home.Id, _away.Id, Now.AddDays(-2), null, null);
        _match.RecordResult(2, 1, Now.AddDays(-2).AddHours(2));
        _squad = Squad.Open(_home.Id, season.Id, Now);
        var forward = _squad.AddPlayer("Pelayo Fernández", Position.Forward, null, null, Now);
        var coachId = Guid.NewGuid();
        _squad.AddStaff(coachId, StaffRole.HeadCoach, Now);
        _line = PlayerMatchPerformance.Record(_squad, forward, _match, SquadEditor.Coach(coachId),
            new(true, 90, 1, 1, 3, 2, 0, 3, 1, 0, 1, false, null), Now);
        _manager = new Account(ClubId: _club.Id);
    }

    public MatchPassRequest Ask(Guid requesterUserId, bool sheet = true, bool video = false) =>
        MatchPassRequest.Create(_squad.Id, _home.Id, _match.Id, _club.Id, requesterUserId, "Quien pide", sheet, video, null, Now);

    public Task Approve(MatchPassRequest request, bool sheet) => new ApprovePassRequestHandler(
            _manager, Clubs(), PlayerStore(), CoachStore(),
            Fake<ISquadStore>((nameof(ISquadStore.GetByIdAsync), _ => Task.FromResult<Squad?>(_squad))),
            Requests(request), Matches(), Teams(), Fake<IMatchVideoStore>(), Fake<IMatchPassStore>(), Fake<IMatchPassPriceStore>(), AlertStore(),
            Fake<IPerformanceStore>((nameof(IPerformanceStore.GetBySquadAndMatchAsync), _ => Task.FromResult<IReadOnlyList<PlayerMatchPerformance>>([_line]))),
            Fake<IClubPayoutAccountStore>(), Audit, Options.Create(new PassOptions()), Fake<IUnitOfWork>(), TimeProvider.System)
        .Handle(new ApprovePassRequestCommand(request.Id, sheet, false, false, 0), default);

    public Task Reject(MatchPassRequest request) => new RejectPassRequestHandler(
            _manager, Clubs(), PlayerStore(), CoachStore(), Requests(request), Matches(), Teams(), Fake<IMatchVideoStore>(),
            Fake<IMatchPassStore>(), Fake<IMatchPassPriceStore>(), AlertStore(), Audit, Options.Create(new PassOptions()), Fake<IUnitOfWork>(),
            TimeProvider.System)
        .Handle(new RejectPassRequestCommand(request.Id), default);

    private IClubStore Clubs() => Fake<IClubStore>((nameof(IClubStore.GetByUserIdAsync), args =>
        Task.FromResult((Guid)args[0]! == _manager.UserId ? _club : OtherClubs.FirstOrDefault(c => c.UserId == (Guid)args[0]!))));

    private IPlayerStore PlayerStore() => Fake<IPlayerStore>((nameof(IPlayerStore.GetByUserIdAsync), args =>
        Task.FromResult(Players.FirstOrDefault(p => p.UserId == (Guid)args[0]!))));

    private ICoachStore CoachStore() => Fake<ICoachStore>((nameof(ICoachStore.GetByUserIdAsync), args =>
        Task.FromResult(Coaches.FirstOrDefault(c => c.UserId == (Guid)args[0]!))));

    private static IMatchPassRequestStore Requests(MatchPassRequest request) => Fake<IMatchPassRequestStore>(
        (nameof(IMatchPassRequestStore.GetByIdAsync), _ => Task.FromResult<MatchPassRequest?>(request)));

    private IMatchStore Matches() => Fake<IMatchStore>(
        (nameof(IMatchStore.GetByIdAsync), _ => Task.FromResult<Match?>(_match)),
        (nameof(IMatchStore.GetByIdsAsync), _ => Task.FromResult<IReadOnlyList<Match>>([_match])));

    private ITeamStore Teams() => Fake<ITeamStore>((nameof(ITeamStore.GetByIdsAsync), _ => Task.FromResult<IReadOnlyList<Team>>([_home, _away])));

    private IAlertStore AlertStore() => Fake<IAlertStore>((nameof(IAlertStore.Add), args => Run(() => Alerts.Add((Alert)args[0]!))));
}
