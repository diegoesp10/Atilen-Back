using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Attendance;
using Atilen.Application.Licensing;
using Atilen.Application.Seasons;
using Atilen.Domain.Attendance;
using Atilen.Domain.Clubs;
using Atilen.Domain.Common;
using Atilen.Domain.Competitions;
using Atilen.Domain.Licensing;
using Atilen.Domain.Matches;
using Atilen.Domain.Teams;

namespace Atilen.Application.Tests.Attendance;

// Un club con un equipo y su temporada a domingo 29-11-2026 a mediodía (hora de España): un partido de fuera, uno en casa
// jugado, el de hoy por la tarde, uno de la semana que viene, uno cancelado y uno de otros dos equipos.
internal sealed class AttendanceFixture
{
    public static readonly DateTimeOffset Start = new(2026, 11, 29, 11, 0, 0, TimeSpan.Zero);

    public Club Club { get; } = Club.Register(Guid.NewGuid(), "CD Vallobín", Start);
    public Club RivalClub { get; } = Club.Register(Guid.NewGuid(), "Real Titánico", Start);
    public Team Team { get; } = Team.Create("CD Vallobín", "VAL", null);
    public Team Rival { get; } = Team.Create("Real Titánico", "TIT", null);
    public Team Third { get; } = Team.Create("UD Llanera", "LLA", null);
    public Competition Competition { get; } = Competition.Create("Liga", "Primera", CompetitionLevel.Regional, 1, null, "Asturias", null);
    public Guid SeasonId { get; }
    public Match Away { get; }
    public Match Played { get; }
    public Match Today { get; }
    public Match Upcoming { get; }
    public Match Cancelled { get; }
    public Match Foreign { get; }
    public MemoryAttendances Attendances { get; } = new();
    public List<OwnMatch> OwnMatches { get; } = [];
    public FakeTimeProvider Clock { get; } = new(Start);
    public AttendanceUser ClubUser => new(Club.UserId, ClubId: Club.Id, Type: AccountType.Club);
    public static AttendanceUser Anonymous => new(null);
    public int Saves { get; private set; }
    public bool Licensed { get; set; } = true;
    // Equipos del club sin liga en la temporada (un filial recién vinculado, sin calendario todavía).
    public HashSet<Guid> WithoutLeague { get; } = [];
    private readonly List<Match> _matches = [];
    private readonly List<Team> _teams = [];

    public AttendanceFixture()
    {
        var season = Competition.AddSeason("2026/2027", new(2026, 8, 1), new(2027, 6, 30), null);
        Competition.MarkCurrent(season.Id);
        SeasonId = season.Id;
        Club.AddTeam(Team.Id, Start);
        RivalClub.AddTeam(Rival.Id, Start);
        _teams.AddRange([Team, Rival, Third]);

        Away = Match.Schedule(season.Id, 1, Rival.Id, Team.Id, Start.AddDays(-9), null, null);
        Away.RecordResult(1, 0, Start.AddDays(-9).AddHours(2));
        Played = Match.Schedule(season.Id, 2, Team.Id, Rival.Id, Start.AddDays(-2), null, null);
        Played.RecordResult(2, 1, Start.AddDays(-2).AddHours(2));
        Today = Match.Schedule(season.Id, 6, Team.Id, Third.Id, Start.AddHours(4), null, null);
        Upcoming = Match.Schedule(season.Id, 7, Team.Id, Rival.Id, Start.AddDays(5), null, null);
        Cancelled = Match.Schedule(season.Id, 5, Team.Id, Third.Id, Start.AddDays(-5), null, null);
        Cancelled.Cancel();
        Foreign = Match.Schedule(season.Id, 2, Rival.Id, Third.Id, Start.AddDays(-2), null, null);
        Foreign.RecordResult(0, 0, Start.AddDays(-2).AddHours(2));
        _matches.AddRange([Away, Played, Today, Upcoming, Cancelled, Foreign]);
    }

    public Match Add(Match match)
    {
        _matches.Add(match);
        return match;
    }

    // Otro equipo del club (un filial), vinculado después del primero.
    public Team AddClubTeam(string name, DateTimeOffset addedAt)
    {
        var team = Team.Create(name, "VAL", null);
        _teams.Add(team);
        Club.AddTeam(team.Id, addedAt);
        return team;
    }

    // Una taquilla apuntada a mano sin pasar por los handlers (lo que quedó de antes o de otra temporada).
    public static MatchAttendance Recorded(Guid clubId, Guid teamId, Guid matchId, int freeEntries, DateTimeOffset now)
    {
        var attendance = MatchAttendance.Create(clubId, teamId, matchId, now);
        attendance.Record(freeEntries, [], null, now);
        return attendance;
    }

    private IClubStore Clubs => Stub<IClubStore>((method, args) => method switch
    {
        nameof(IClubStore.GetByUserIdAsync) => Task.FromResult(new[] { Club, RivalClub }.FirstOrDefault(c => c.UserId == (Guid)args![0]!)),
        nameof(IClubStore.GetByIdAsync) => Task.FromResult(new[] { Club, RivalClub }.FirstOrDefault(c => c.Id == (Guid)args![0]!)),
        _ => throw new NotSupportedException(method),
    });
    private ITeamStore Teams => Stub<ITeamStore>((method, args) => method switch
    {
        nameof(ITeamStore.GetByIdsAsync) => Task.FromResult<IReadOnlyList<Team>>(
            _teams.Where(t => ((IEnumerable<Guid>)args![0]!).Contains(t.Id)).ToList()),
        _ => throw new NotSupportedException(method),
    });
    private IMatchStore Matches => Stub<IMatchStore>((method, args) => method switch
    {
        nameof(IMatchStore.GetByIdAsync) => Task.FromResult(_matches.FirstOrDefault(m => m.Id == (Guid)args![0]!)),
        nameof(IMatchStore.GetTeamMatchesAsync) => Task.FromResult<IReadOnlyList<Match>>(
            _matches.Where(m => m.SeasonId == (Guid)args![0]! && m.Involves((Guid)args[1]!)).ToList()),
        _ => throw new NotSupportedException(method),
    });
    private ICompetitionStore Competitions => Stub<ICompetitionStore>((method, args) => method switch
    {
        nameof(ICompetitionStore.GetByTeamAsync) => Task.FromResult<Competition?>(Competition),
        nameof(ICompetitionStore.GetByTeamsAsync) => Task.FromResult<IReadOnlyDictionary<Guid, Competition>>(
            ((IEnumerable<Guid>)args![0]!).Where(id => !WithoutLeague.Contains(id)).ToDictionary(id => id, _ => Competition)),
        _ => throw new NotSupportedException(method),
    });
    private IOwnMatchStore OwnStore => Stub<IOwnMatchStore>((method, args) => method switch
    {
        nameof(IOwnMatchStore.GetByIdAsync) => Task.FromResult(OwnMatches.FirstOrDefault(m => m.Id == (Guid)args![0]!)),
        nameof(IOwnMatchStore.GetByClubAsync) => Task.FromResult<IReadOnlyList<OwnMatch>>(OwnMatches.Where(m => m.ClubId == (Guid)args![0]!).ToList()),
        nameof(IOwnMatchStore.Add) => Done(() => OwnMatches.Add((OwnMatch)args![0]!)),
        nameof(IOwnMatchStore.Remove) => Done(() => OwnMatches.Remove((OwnMatch)args![0]!)),
        _ => throw new NotSupportedException(method),
    });
    private static object? Done(Action action)
    {
        action();
        return null;
    }
    private HomeFixtures Fixtures => new(Matches, OwnStore);
    private IUnitOfWork Unit => Stub<IUnitOfWork>((_, _) => Task.FromResult(++Saves));
    // Con licencia, la prueba recién empezada; sin ella, una prueba que acabó hace un mes.
    private ILicenseGate Licenses => Stub<ILicenseGate>((method, args) => method == nameof(ILicenseGate.EnsureForClubAsync)
        ? Task.FromResult(AccountLicense.StartForClub(((Club)args![0]!).Id, DateOnly.FromDateTime(Start.UtcDateTime).AddDays(Licensed ? 0 : -60), 30, Start))
        : throw new NotSupportedException(method));

    public RecordMatchAttendanceHandler Record(ICurrentUser user) => new(user, Clubs, Licenses, Teams, Fixtures, Attendances, Unit, Clock);

    public DeleteMatchAttendanceHandler Delete(ICurrentUser user) => new(user, Clubs, Licenses, Teams, Fixtures, Attendances, Unit, Clock);

    public GetClubAttendanceHandler Get(ICurrentUser user, ISeasonContext? seasons = null) =>
        new(user, Clubs, Licenses, Teams, Matches, OwnStore, Competitions, seasons ?? new NoSeasons(), Attendances, Clock);

    public CreateOwnMatchHandler CreateOwn(ICurrentUser user) => new(user, Clubs, Licenses, Teams, OwnStore, Attendances, Unit, Clock);

    public UpdateOwnMatchHandler UpdateOwn(ICurrentUser user) => new(user, Clubs, Licenses, Teams, OwnStore, Attendances, Unit, Clock);

    public DeleteOwnMatchHandler DeleteOwn(ICurrentUser user) => new(user, Clubs, Licenses, OwnStore, Attendances, Unit, Clock);

    public ExportClubAttendanceHandler Export(ICurrentUser user) => new(Get(user), Clock);

    private BoxOfficeAccess Access(ICurrentUser user) => new(user, Clubs, Licenses, Fixtures, Attendances, Clock);

    private BoxOfficeView View => new(Attendances, Teams, Clock);

    public GetBoxOfficeHandler BoxOffice(ICurrentUser user) => new(Access(user), View);

    public GetBoxOfficeStampHandler Stamp(ICurrentUser user) => new(Access(user), Attendances);

    public SetBoxOfficeTicketsHandler SetTickets(ICurrentUser user) => new(Access(user), View, Attendances, Unit, Clock);

    public OpenBoxOfficeHandler Open(ICurrentUser user) => new(Access(user), View, Attendances, Unit, Clock);

    public RecordBoxOfficeEntriesHandler Entries(ICurrentUser user) => new(Access(user), View, Attendances, Unit, Clock);

    public CloseBoxOfficeHandler Close(ICurrentUser user) => new(Access(user), View, Unit, Clock);

    public CreateDoorLinkHandler CreateLink(ICurrentUser user) => new(Access(user), View, Attendances, Unit, Clock);

    public RemoveDoorLinkHandler RemoveLink(ICurrentUser user) => new(Access(user), View, Unit, Clock);
}
