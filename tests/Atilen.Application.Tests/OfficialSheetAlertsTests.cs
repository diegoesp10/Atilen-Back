using Atilen.Application.OfficialSheets;
using Atilen.Domain.Alerts;
using Atilen.Domain.Clubs;
using Atilen.Domain.Common;
using Atilen.Domain.Matches;
using Atilen.Domain.OfficialSheets;
using Atilen.Domain.Performances;
using Atilen.Domain.Players;
using Atilen.Domain.Squads;
using Atilen.Domain.Teams;

namespace Atilen.Application.Tests;

// Cuando llega el acta oficial cerrada, la app avisa por igual a los dos equipos del partido (Diego, 11-12-2026): a su
// club y a su cuerpo técnico, con lo que dice el comparador de su acta interna.
public class OfficialSheetAlertsTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 13, 20, 0, 0, TimeSpan.Zero);

    private sealed class Scene
    {
        public FakeTimeProvider Clock { get; } = new(Now);
        public Team Vallobin { get; } = Team.Create("CD Vallobín", "VAL", null);
        public Team Titanico { get; } = Team.Create("Real Titánico", "TIT", null);
        public Club HomeClub { get; } = Club.Register(Guid.NewGuid(), "CD Vallobín", Now);
        public Club AwayClub { get; } = Club.Register(Guid.NewGuid(), "Real Titánico", Now);
        public Guid HomeCoach { get; } = Guid.NewGuid();
        public Guid AwayCoach { get; } = Guid.NewGuid();
        public Squad Home { get; }
        public Squad Away { get; }
        public Match Match { get; }
        public OfficialMatchSheet Sheet { get; }
        public List<PlayerMatchPerformance> Lines { get; } = [];
        public List<Alert> Alerts { get; } = [];
        public DateTimeOffset? AskedSince { get; private set; }
        // Sin ella, el Titánico no tiene plantilla en la app.
        public bool AwayInApp { get; init; } = true;

        public Scene()
        {
            var seasonId = Guid.NewGuid();
            HomeClub.AddTeam(Vallobin.Id, Now);
            AwayClub.AddTeam(Titanico.Id, Now);
            Home = Squad.Create(Vallobin.Id, seasonId, HomeCoach, Now.AddDays(-30));
            Away = Squad.Create(Titanico.Id, seasonId, AwayCoach, Now.AddDays(-30));
            var pelayo = Home.AddPlayer("Pelayo Fernández García", Position.Forward, 9, null, Now.AddDays(-30));
            Away.AddPlayer("Xuan Menéndez Álvarez", Position.Defender, 4, null, Now.AddDays(-30));
            Match = Match.Schedule(seasonId, 12, Vallobin.Id, Titanico.Id, Now.AddDays(-1), null, null);
            Match.RecordResult(2, 1, Now.AddDays(-1).AddHours(2));

            // El cuerpo técnico del Vallobín apuntó un gol de Pelayo; el acta de la federación le da dos.
            Lines.Add(PlayerMatchPerformance.Record(Home, pelayo, Match, SquadEditor.Coach(HomeCoach),
                new PerformanceStats(true, 90, 1, 0, 2, 1, 0, 0, 0, 0, 0, false, null), Now.AddDays(-1).AddHours(1)));
            Sheet = OfficialMatchSheet.Create(Match.Id, "asturfutbol", "1", null, Now);
            Sheet.Apply(new OfficialSheetData(null, "C.D. Vallobin", "Real Titanico", 2, 1,
                [
                    new(MatchSide.Home, 9, "FERNANDEZ GARCIA, PELAYO", true, 0, null, 90, 2, 0, 0, 0, false),
                    new(MatchSide.Away, 4, "MENENDEZ ALVAREZ, XUAN", true, 0, null, 90, 0, 0, 0, 0, false),
                ],
                [
                    new(MatchSide.Home, OfficialEventType.Goal, 20, null, "FERNANDEZ GARCIA, PELAYO", null),
                    new(MatchSide.Home, OfficialEventType.Goal, 60, null, "FERNANDEZ GARCIA, PELAYO", null),
                    new(MatchSide.Away, OfficialEventType.Goal, 70, null, "MENENDEZ ALVAREZ, XUAN", null),
                ]), Now.AddHours(-2));
        }

        public SyncOfficialSheetAlertsHandler Handler() => new(
            Stub<IOfficialSheetStore>((method, args) => method switch
            {
                nameof(IOfficialSheetStore.GetClosedSinceAsync) => Closed((DateTimeOffset)args![0]!),
                nameof(IOfficialSheetStore.GetByMatchAsync) => Task.FromResult<OfficialMatchSheet?>(Sheet),
                _ => throw new NotSupportedException(method),
            }),
            Stub<IMatchStore>((method, _) => method switch
            {
                nameof(IMatchStore.GetByIdsAsync) => Task.FromResult<IReadOnlyList<Match>>([Match]),
                _ => throw new NotSupportedException(method),
            }),
            Stub<ITeamStore>((method, _) => method switch
            {
                nameof(ITeamStore.GetByIdsAsync) => Task.FromResult<IReadOnlyList<Team>>([Vallobin, Titanico]),
                _ => throw new NotSupportedException(method),
            }),
            Stub<ISquadStore>((method, args) => method switch
            {
                nameof(ISquadStore.GetByTeamAndSeasonAsync) => Task.FromResult(new[] { Home, Away }.FirstOrDefault(s => s.TeamId == (Guid)args![0]! && (AwayInApp || s != Away))),
                _ => throw new NotSupportedException(method),
            }),
            Stub<IClubStore>((method, args) => method switch
            {
                nameof(IClubStore.GetByTeamAsync) => Task.FromResult(new[] { HomeClub, AwayClub }.FirstOrDefault(c => c.Teams.Any(t => t.TeamId == (Guid)args![0]!))),
                _ => throw new NotSupportedException(method),
            }),
            Stub<IPerformanceStore>((method, args) => method switch
            {
                nameof(IPerformanceStore.GetBySquadAndMatchAsync) => Task.FromResult<IReadOnlyList<PlayerMatchPerformance>>(
                    Lines.Where(l => l.SquadId == (Guid)args![0]! && l.MatchId == (Guid)args[1]!).ToList()),
                _ => throw new NotSupportedException(method),
            }),
            Stub<IAlertStore>((method, args) => method switch
            {
                nameof(IAlertStore.GetAllByKeyPrefixAsync) => Task.FromResult<IReadOnlyList<Alert>>(Alerts.Where(a => a.Key.StartsWith((string)args![0]!, StringComparison.Ordinal)).ToList()),
                nameof(IAlertStore.Add) => Added((Alert)args![0]!),
                _ => throw new NotSupportedException(method),
            }),
            Stub<IUnitOfWork>((_, _) => Task.FromResult(1)),
            Clock);

        private Task<IReadOnlyList<Guid>> Closed(DateTimeOffset since)
        {
            AskedSince = since;
            return Task.FromResult<IReadOnlyList<Guid>>([Match.Id]);
        }

        private object? Added(Alert alert)
        {
            Alerts.Add(alert);
            return null;
        }
    }

    [Fact]
    public async Task Both_teams_hear_that_the_official_sheet_arrived_each_with_its_comparison()
    {
        var s = new Scene();

        var result = await s.Handler().Handle(new(), default);

        Assert.Equal(new OfficialSheetAlertsSynced(1, 4), result);
        Assert.Equal(Now - SyncOfficialSheetAlertsHandler.Recent, s.AskedSince);
        Assert.All(s.Alerts, a =>
        {
            Assert.Equal(AlertKind.OfficialSheetArrived, a.Kind);
            Assert.Equal("Ha llegado el acta oficial", a.Title);
            Assert.StartsWith("La federación ha publicado el acta cerrada de CD Vallobín - Real Titánico (jornada 12).", a.Message);
        });

        // El Vallobín, que la rellenó: al comparador, con su discrepancia. El club y su cuerpo técnico, lo mismo.
        var home = s.Alerts.Where(a => a.ClubId == s.HomeClub.Id || a.CoachId == s.HomeCoach).ToList();
        Assert.Equal(2, home.Count);
        Assert.All(home, a =>
        {
            Assert.EndsWith("El acta interna del equipo tiene 1 discrepancia con ella: revísala en el comparador.", a.Message);
            Assert.Equal($"/plantillas/{s.Home.Id}/partidos/{s.Match.Id}?tab=comparador", a.Link);
        });

        // El Titánico, sin acta interna: a rellenarla, precargada con la oficial.
        var away = s.Alerts.Where(a => a.ClubId == s.AwayClub.Id || a.CoachId == s.AwayCoach).ToList();
        Assert.Equal(2, away.Count);
        Assert.All(away, a =>
        {
            Assert.Contains("sigue sin rellenar: al abrirla se precarga con ella", a.Message);
            Assert.Equal($"/plantillas/{s.Away.Id}/partidos/{s.Match.Id}?tab=interna", a.Link);
        });
    }

    [Fact]
    public async Task Each_team_hears_it_once_and_a_matching_sheet_says_so()
    {
        var s = new Scene();
        s.Lines[0].Update(new PerformanceStats(true, 90, 2, 0, 2, 1, 0, 0, 0, 0, 0, false, null),
            s.Home.Players.Single(), s.Match, SquadEditor.Coach(s.HomeCoach), Now.AddDays(-1).AddHours(3));

        await s.Handler().Handle(new(), default);
        var again = await s.Handler().Handle(new(), default);

        Assert.Equal(new OfficialSheetAlertsSynced(0, 0), again);
        Assert.Equal(4, s.Alerts.Count);
        Assert.All(s.Alerts.Where(a => a.ClubId == s.HomeClub.Id || a.CoachId == s.HomeCoach),
            a => Assert.EndsWith("Coincide con el acta interna del equipo en titularidad, minutos, goles y tarjetas.", a.Message));
    }

    [Fact]
    public async Task A_team_without_squad_in_the_app_gets_nothing_and_the_other_still_does()
    {
        var s = new Scene { AwayInApp = false };

        var result = await s.Handler().Handle(new(), default);

        Assert.Equal(new OfficialSheetAlertsSynced(1, 2), result);
        Assert.All(s.Alerts, a => Assert.True(a.ClubId == s.HomeClub.Id || a.CoachId == s.HomeCoach));
    }
}
