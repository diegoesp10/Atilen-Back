using System.Reflection;
using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Common;
using Atilen.Application.Jobs;
using Atilen.Application.Matches.GetMatchPreview;
using Atilen.Application.Stats.PreviewAccuracy;
using Atilen.Domain.Competitions;
using Atilen.Domain.Matches;
using Atilen.Domain.OfficialSheets;
using Atilen.Domain.Standings;
using Atilen.Domain.Teams;

namespace Atilen.Application.Tests;

// Aciertos de la previa: cada partido jugado se compara con la previa que se vio antes de empezar, la misma de la pantalla
// del partido (solo con lo jugado antes de su inicio). El trabajo «Aciertos de la previa» la guarda partido a partido y los
// aciertos se cuentan de lo guardado.
public class PreviewAccuracyTests
{
    private static readonly DateTimeOffset Start = new(2026, 9, 6, 17, 0, 0, TimeSpan.Zero);

    private readonly MemoryChecks _checks = new();
    private readonly FakeClock _clock = new(Start.AddDays(40));

    private readonly Team[] _teams = Enumerable.Range(0, 6).Select(i => Team.Create($"Equipo {i}", $"EQ{i}", null)).ToArray();
    private readonly Competition _first = Competition.Create("1ª AsturFútbol", "1ª AsturFútbol", CompetitionLevel.Regional, 1, null, "Asturias", null);
    private readonly Competition _second = Competition.Create("2ª AsturFútbol", "2ª AsturFútbol", CompetitionLevel.Regional, 2, null, "Asturias", null);
    private readonly Season _season;
    private readonly Season _secondSeason;
    private readonly List<Match> _matches = [];

    public PreviewAccuracyTests()
    {
        _season = _first.AddSeason("2026/2027", new DateOnly(2026, 8, 1), new DateOnly(2027, 6, 30), null);
        _first.MarkCurrent(_season.Id);
        _secondSeason = _second.AddSeason("2026/2027", new DateOnly(2026, 8, 1), new DateOnly(2027, 6, 30), null);
        _second.MarkCurrent(_secondSeason.Id);
    }

    // Una liga de seis en la que el 0 lo gana todo, el 1 todo menos contra el 0, y así: las primeras jornadas, con poca
    // información, y las últimas, con un favorito claro. Tres partidos por jornada, dos a la misma hora.
    private void League()
    {
        var round = new[]
        {
            new[] { (0, 5), (1, 4), (2, 3) },
            new[] { (5, 1), (4, 2), (3, 0) },
            new[] { (0, 2), (1, 3), (5, 4) },
            new[] { (3, 5), (2, 1), (4, 0) },
            new[] { (0, 1), (2, 5), (3, 4) },
        };
        for (var day = 0; day < round.Length; day++)
        {
            for (var game = 0; game < 3; game++)
            {
                var (home, away) = round[day][game];
                var winnerIsHome = home < away;
                Add(_season, day + 1, home, away, day * 7 + (game == 2 ? 1 : 0), winnerIsHome ? 2 : 0, winnerIsHome ? 0 : 1);
            }
        }
    }

    private Match Add(Season season, int matchday, int home, int away, int days, int homeGoals, int awayGoals)
    {
        var match = Match.Schedule(season.Id, matchday, _teams[home].Id, _teams[away].Id, Start.AddDays(days), null, null);
        match.RecordResult(homeGoals, awayGoals, Start.AddDays(days));
        _matches.Add(match);
        return match;
    }

    [Fact]
    public async Task Each_check_has_exactly_the_odds_of_the_match_preview()
    {
        League();
        var pending = Match.Schedule(_season.Id, 6, _teams[5].Id, _teams[0].Id, Start.AddDays(35), null, null);
        _matches.Add(pending);

        var checks = PreviewChecks.Of(_matches);

        // Lo que está por jugar no tiene acierto ni fallo.
        Assert.Equal(15, checks.Count);
        Assert.DoesNotContain(checks, c => c.MatchId == pending.Id);
        foreach (var check in checks)
        {
            var preview = await PreviewHandler().Handle(new GetMatchPreviewQuery(check.MatchId), default);
            var p = preview.Prediction;
            Assert.Equal((p.HomeWin, p.Draw, p.AwayWin, p.MostLikelyScore, p.Pick), (check.Odds.HomeWin, check.Odds.Draw, check.Odds.AwayWin, check.Odds.MostLikelyScore, check.Odds.Pick));
        }
    }

    [Fact]
    public void Matches_kicking_off_at_the_same_time_do_not_know_each_other()
    {
        var a = Add(_season, 1, 0, 1, 0, 5, 0);
        var b = Add(_season, 1, 2, 3, 0, 0, 4);
        var later = Add(_season, 1, 4, 5, 1, 1, 1);

        var checks = PreviewChecks.Of(_matches).ToDictionary(c => c.MatchId);

        // Sin nada jugado antes, los dos primeros son de equipos medios: misma previa, el local favorito.
        Assert.Equal(checks[a.Id].Odds, checks[b.Id].Odds);
        Assert.Equal(PreviewPick.Home, checks[a.Id].Odds.Pick);
        Assert.True(checks[a.Id].Hit);
        Assert.False(checks[b.Id].Hit);
        // El de una hora después ya sabe que se marcaron nueve goles: más goles esperados.
        Assert.True(checks[later.Id].Odds.ExpectedHomeGoals > checks[a.Id].Odds.ExpectedHomeGoals);
        Assert.False(checks[later.Id].Hit);
    }

    [Fact]
    public async Task The_tally_counts_hits_misses_and_exact_scores_by_league_matchday_and_confidence()
    {
        League();
        Add(_secondSeason, 1, 0, 1, 0, 1, 0);
        Add(_secondSeason, 1, 2, 3, 0, 1, 1);
        await Refresh();

        var result = await AccuracyHandler().Handle(new GetPreviewAccuracyQuery(_first.Id, null), default);

        var checks = PreviewChecks.Of(_matches.Where(m => m.SeasonId == _season.Id)).ToList();
        var hits = checks.Count(c => c.Hit);
        Assert.Equal("2026/2027", result.SeasonLabel);
        // La 2ª, sin nada jugado antes: un 1-0 en casa (acierta el ganador) y un 1-1 (falla el ganador, pero es el
        // resultado más probable entre dos equipos medios: el exacto se cuenta aparte).
        Assert.Equal(["1ª AsturFútbol", "2ª AsturFútbol"], result.Leagues.Select(l => l.Name));
        Assert.Equal((2, 1, 1), (result.Leagues[1].Tally.Matches, result.Leagues[1].Tally.Hits, result.Leagues[1].Tally.Draws));
        Assert.Equal(1, result.Leagues[1].Tally.ExactScores);
        Assert.Equal((17, hits + 1, 17 - hits - 1), (result.Total.Matches, result.Total.Hits, result.Total.Misses));
        Assert.Equal(result.Total.Matches, result.Matchdays.Sum(d => d.Tally.Matches));
        Assert.Equal(result.Total.Hits, result.Confidence.Sum(c => c.Tally.Hits));
        Assert.All(result.Confidence.Where(c => c.Tally.Matches > 0), c => Assert.InRange(c.AverageProbability * 100, c.FromPercent, c.ToPercent ?? 100));
        Assert.Equal([(0, (int?)40), (40, 50), (50, 60), (60, 70), (70, null)], result.Confidence.Select(c => (c.FromPercent, c.ToPercent)));

        // La liga pedida: su cuenta, sus jornadas y los partidos de la última jugada.
        var league = result.Competition!;
        Assert.Equal((15, hits), (league.Tally.Matches, league.Tally.Hits));
        Assert.Equal([5, 4, 3, 2, 1], league.PlayedMatchdays);
        Assert.Equal(5, league.Matchday);
        Assert.Equal(3, league.Matches.Count);
        Assert.Equal(checks.Where(c => c.Matchday == 5).Select(c => (c.MatchId, c.Hit)).Order(), league.Matches.Select(m => (m.MatchId, m.Hit)).Order());
        // El primero y el segundo, que no encajan nunca: la previa ve el empate y falla con el 2-0.
        var top = league.Matches.Single(m => m.HomeTeam.Name == "Equipo 0");
        Assert.Equal((PreviewPick.Draw, 2, 0, false), (top.Pick, top.HomeGoals, top.AwayGoals, top.Hit));

        var earlier = await AccuracyHandler().Handle(new GetPreviewAccuracyQuery(_first.Id, 2), default);
        Assert.Equal(2, earlier.Competition!.Matchday);
        Assert.All(earlier.Competition.Matches, m => Assert.Equal(2, m.Matchday));
    }

    [Fact]
    public async Task A_league_not_played_in_the_season_has_no_detail()
    {
        League();
        await Refresh();

        var result = await AccuracyHandler().Handle(new GetPreviewAccuracyQuery(Guid.NewGuid(), null), default);

        Assert.Null(result.Competition);
        Assert.Single(result.Leagues);
        Assert.Equal(15, result.Total.Matches);
    }

    [Fact]
    public async Task Each_asked_team_gets_its_own_matches_matchday_by_matchday()
    {
        League();
        Add(_secondSeason, 1, 0, 1, 0, 1, 0);
        await Refresh();
        var checks = PreviewChecks.Of(_matches.Where(m => m.SeasonId == _season.Id)).ToList();

        var result = await AccuracyHandler().Handle(new GetPreviewAccuracyQuery(null, null, [_teams[3].Id, _teams[0].Id, _teams[3].Id, Guid.NewGuid()]), default);

        // En el orden pedido, sin repetir, sin el equipo que no ha jugado y una entrada por liga: el 0 jugó en las dos.
        Assert.Equal(
            [("Equipo 3", "1ª AsturFútbol"), ("Equipo 0", "1ª AsturFútbol"), ("Equipo 0", "2ª AsturFútbol")],
            result.Teams.Select(t => (t.Team.Name, t.CompetitionName)));
        var three = result.Teams[0];
        Assert.Equal([1, 2, 3, 4, 5], three.Matches.Select(m => m.Matchday));
        Assert.All(three.Matches, m => Assert.True(m.HomeTeam.Id == _teams[3].Id || m.AwayTeam.Id == _teams[3].Id));
        var own = checks.Where(c => three.Matches.Any(m => m.MatchId == c.MatchId)).ToList();
        Assert.Equal((5, own.Count(c => c.Hit)), (three.Tally.Matches, three.Tally.Hits));
        Assert.Equal(own.Select(c => (c.MatchId, c.Hit)).Order(), three.Matches.Select(m => (m.MatchId, m.Hit)).Order());
        Assert.Single(result.Teams[2].Matches);

        // Sin equipos pedidos, nada; y lo general no cambia por pedirlos.
        var plain = await AccuracyHandler().Handle(new GetPreviewAccuracyQuery(null, null), default);
        Assert.Empty(plain.Teams);
        Assert.Equal(plain.Total, result.Total);
    }

    [Fact]
    public async Task Refreshing_saves_each_played_match_once_and_then_only_the_new_matchday()
    {
        League();
        var pending = Match.Schedule(_season.Id, 6, _teams[5].Id, _teams[0].Id, Start.AddDays(35), null, null);
        _matches.Add(pending);

        var first = await Refresh();

        // Lo que está por jugar no se guarda; lo jugado, una vez, con la misma previa que la pantalla del partido.
        Assert.Equal((15, 0, 0), (first.Added, first.Changed, first.Removed));
        Assert.Equal(15, _checks.Rows.Count);
        var expected = PreviewChecks.Of(_matches).ToDictionary(c => c.MatchId);
        Assert.All(_checks.Rows, row =>
        {
            var check = expected[row.MatchId];
            Assert.Equal((check.Odds.Pick, check.Odds.PickProbability, check.Odds.MostLikelyScore, check.Hit, check.ExactScore),
                (row.Pick, row.PickProbability, row.MostLikelyScore, row.Hit, row.ExactScore));
            Assert.Equal(_first.Id, row.CompetitionId);
        });
        Assert.Equal([1, 2, 3, 4, 5], first.Changes.Single().Matchdays);
        Assert.Equal(1, _checks.Saves);

        // Sin resultados nuevos no cambia nada ni se guarda.
        var again = await Refresh();
        Assert.False(again.AnyChange);
        Assert.Equal(1, _checks.Saves);
        Assert.StartsWith("Sin cambios: 15 partidos de 1 liga al día", again.Describe());

        // Se juega la jornada 6: solo entra ese partido, sin tocar los anteriores.
        _clock.Advance(TimeSpan.FromDays(1));
        pending.RecordResult(0, 3, Start.AddDays(35));
        var sixth = await Refresh();
        Assert.Equal((1, 0, 0), (sixth.Added, sixth.Changed, sixth.Removed));
        var change = Assert.Single(sixth.Changes);
        Assert.Equal(("1ª AsturFútbol", 1), (change.League, change.Matches));
        Assert.Equal([6], change.Matchdays);
        Assert.StartsWith("1 nuevo: 1ª AsturFútbol J6 (1 partido)", sixth.Describe());
        Assert.Equal(_clock.GetUtcNow(), _checks.Rows.Single(r => r.MatchId == pending.Id).UpdatedAt);
        Assert.All(_checks.Rows.Where(r => r.MatchId != pending.Id), r => Assert.Equal(Start.AddDays(40), r.UpdatedAt));
    }

    [Fact]
    public async Task A_corrected_result_updates_its_match_and_the_previews_of_the_later_ones()
    {
        League();
        await Refresh();
        // El primero de la jornada 4 lo ganó el local 2-0.
        var corrected = _matches.First(m => m.Matchday == 4);
        Assert.Equal(PreviewPick.Home, _checks.Rows.Single(r => r.MatchId == corrected.Id).Result);

        // Un resultado de despacho le da la vuelta: su acierto se rehace y las previas de después ya saben otra cosa.
        corrected.RecordResult(0, 5, Start.AddDays(21));
        var result = await Refresh();

        var after = _checks.Rows.Single(r => r.MatchId == corrected.Id);
        Assert.Equal((0, 5, PreviewPick.Away), (after.HomeGoals, after.AwayGoals, after.Result));
        Assert.Equal(after.Pick == PreviewPick.Away, after.Hit);
        Assert.Equal(0, result.Added);
        Assert.True(result.Changed > 1);
        Assert.Equal(4, result.Changes.Single().Matchdays[0]);
        Assert.DoesNotContain(result.Changes.Single().Matchdays, day => day < 4);
    }

    [Fact]
    public async Task A_match_that_is_no_longer_played_leaves_the_count()
    {
        League();
        await Refresh();
        var gone = _matches[^1];
        _matches.Remove(gone);

        var result = await Refresh();

        Assert.Equal(1, result.Removed);
        Assert.DoesNotContain(_checks.Rows, r => r.MatchId == gone.Id);
        Assert.StartsWith("1 quitado (ya no está jugado): 1ª AsturFútbol J5 (1 partido)", result.Describe());
    }

    [Fact]
    public async Task The_admin_status_says_what_is_left_to_count_by_league_and_matchday()
    {
        League();

        // Antes del trabajo, todo jugado está por contar.
        var empty = await StatusHandler().Handle(new GetPreviewAccuracyStatusQuery(), default);
        Assert.Equal(15, empty.Pending);
        Assert.Equal(0, empty.Total.Matches);
        Assert.Equal([5, 4, 3, 2, 1], empty.Leagues.Single().Matchdays.Select(d => d.Matchday));
        Assert.All(empty.Leagues.Single().Matchdays, d => Assert.Equal((3, (DateTimeOffset?)null), (d.Pending, d.UpdatedAt)));

        await Refresh();
        var ready = await StatusHandler().Handle(new GetPreviewAccuracyStatusQuery(), default);
        var league = ready.Leagues.Single();
        Assert.Equal((0, 15, (int?)5), (ready.Pending, ready.Total.Matches, league.LastMatchday));
        Assert.Equal(Start.AddDays(40), ready.UpdatedAt);
        Assert.Equal(league.Tally, ready.Total);
        Assert.Equal(15, league.Matchdays.Sum(d => d.Tally.Matches));
        Assert.Equal(JobNames.PreviewAccuracy, ready.Job!.Name);

        // Un resultado corregido queda pendiente en su jornada hasta la siguiente pasada.
        _matches.First(m => m.Matchday == 2).RecordResult(7, 7, Start.AddDays(7));
        var stale = await StatusHandler().Handle(new GetPreviewAccuracyStatusQuery(), default);
        Assert.Equal(1, stale.Pending);
        Assert.Equal(1, stale.Leagues.Single().Matchdays.Single(d => d.Matchday == 2).Pending);
    }

    [Fact]
    public void Matchdays_in_a_summary_are_grouped_in_ranges()
    {
        Assert.Equal("J14", PreviewAccuracyRefreshed.MatchdayRanges([14]));
        Assert.Equal("J3, J7–J9", PreviewAccuracyRefreshed.MatchdayRanges([3, 7, 8, 9]));
    }

    private Task<PreviewAccuracyRefreshed> Refresh() => new RefreshPreviewAccuracyHandler(
        Competitions(),
        Matches(),
        _checks,
        new NoSeasons(),
        new JobProgress(_clock),
        _checks,
        _clock).Handle(new RefreshPreviewAccuracyCommand(), default);

    private GetPreviewAccuracyHandler AccuracyHandler() => new(
        Competitions(),
        Stub<ITerritoryStore>((method, _) => method == nameof(ITerritoryStore.GetAllAsync)
            ? Task.FromResult<IReadOnlyList<Territory>>([])
            : throw new NotSupportedException(method)),
        _checks,
        Stub<ITeamStore>((method, _) => method == nameof(ITeamStore.GetByIdsAsync)
            ? Task.FromResult<IReadOnlyList<Team>>(_teams)
            : throw new NotSupportedException(method)),
        new NoSeasons(),
        new PublicDataCache(TimeProvider.System));

    private GetPreviewAccuracyStatusHandler StatusHandler() => new(
        Competitions(),
        Stub<ITerritoryStore>((method, _) => method == nameof(ITerritoryStore.GetAllAsync)
            ? Task.FromResult<IReadOnlyList<Territory>>([])
            : throw new NotSupportedException(method)),
        Matches(),
        _checks,
        new NoSeasons(),
        Stub<IJobsMonitor>((method, args) => method == nameof(IJobsMonitor.GetJobAsync)
            ? Task.FromResult<JobDto?>(new JobDto((string)args![0]!, "Aciertos de la previa", "", 360, true, false, null, null, null))
            : throw new NotSupportedException(method)));

    private ICompetitionStore Competitions() => Stub<ICompetitionStore>((method, _) => method == nameof(ICompetitionStore.GetAllAsync)
        ? Task.FromResult<IReadOnlyList<Competition>>([_second, _first])
        : throw new NotSupportedException(method));

    // Los partidos guardados ahora (sin seguimiento, como la base: cada lectura ve los cambios de después).
    private IMatchStore Matches() => Stub<IMatchStore>((method, args) => method == nameof(IMatchStore.GetBySeasonsAsync)
        ? Task.FromResult<IReadOnlyList<Match>>(_matches.Where(m => ((IEnumerable<Guid>)args![0]!).Contains(m.SeasonId)).ToList())
        : throw new NotSupportedException(method));

    private GetMatchPreviewHandler PreviewHandler() => new(
        new Coach(),
        Stub<IMatchStore>((method, args) => method switch
        {
            nameof(IMatchStore.GetByIdAsync) => Task.FromResult(_matches.FirstOrDefault(m => m.Id == (Guid)args![0]!)),
            nameof(IMatchStore.GetBySeasonAsync) => Task.FromResult<IReadOnlyList<Match>>(_matches.Where(m => m.SeasonId == (Guid)args![0]!).ToList()),
            nameof(IMatchStore.GetBetweenAsync) => Task.FromResult<IReadOnlyList<Match>>([]),
            _ => throw new NotSupportedException(method),
        }),
        Stub<ITeamStore>((method, _) => method == nameof(ITeamStore.GetByIdsAsync)
            ? Task.FromResult<IReadOnlyList<Team>>(_teams)
            : throw new NotSupportedException(method)),
        Stub<IStandingStore>((method, _) => method == nameof(IStandingStore.GetBySeasonAsync)
            ? Task.FromResult<IReadOnlyList<Standing>>([])
            : throw new NotSupportedException(method)),
        Stub<ICompetitionStore>((method, args) => method == nameof(ICompetitionStore.GetBySeasonAsync)
            ? Task.FromResult<Competition?>(new[] { _first, _second }.First(c => c.Seasons.Any(s => s.Id == (Guid)args![0]!)))
            : throw new NotSupportedException(method)),
        Stub<IOfficialSheetStore>((method, _) => method == nameof(IOfficialSheetStore.GetAvailableLinesByMatchIdsAsync)
            ? Task.FromResult<IReadOnlyList<OfficialMatchSheet>>([])
            : throw new NotSupportedException(method)),
        Stub<Atilen.Application.Licensing.ILicenseGate>((_, _) => Task.FromResult(true)));

    private sealed record Coach : ICurrentUser
    {
        public bool IsAuthenticated => true;
        public AccountType? AccountType => Abstractions.Identity.AccountType.Coach;
        public Guid? UserId { get; } = Guid.NewGuid();
        public Guid? PlayerId => null;
        public Guid? CoachId { get; } = Guid.NewGuid();
        public Guid? ClubId => null;
    }

    private static T Stub<T>(Func<string, object?[]?, object?> call) where T : class
    {
        var result = DispatchProxy.Create<T, PlayerInvitationTests.StoreProxy>();
        ((PlayerInvitationTests.StoreProxy)(object)result).Call = call;
        return result;
    }

    // Lo guardado del trabajo, en memoria: lo añadido o quitado cuenta al guardar, como en la base.
    private sealed class MemoryChecks : IMatchPreviewCheckStore, Domain.Common.IUnitOfWork
    {
        private readonly List<MatchPreviewCheck> _saved = [];
        private readonly List<MatchPreviewCheck> _added = [];
        private readonly List<MatchPreviewCheck> _removed = [];

        public IReadOnlyList<MatchPreviewCheck> Rows => _saved;
        public int Saves { get; private set; }

        public Task<IReadOnlyList<MatchPreviewCheck>> GetAllAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<MatchPreviewCheck>>(_saved.ToList());

        public Task<IReadOnlyList<MatchPreviewCheck>> GetBySeasonsAsync(IEnumerable<Guid> seasonIds, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<MatchPreviewCheck>>(_saved.Where(c => seasonIds.Contains(c.SeasonId)).ToList());

        public void Add(MatchPreviewCheck check) => _added.Add(check);

        public void Remove(MatchPreviewCheck check) => _removed.Add(check);

        public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            Saves++;
            _saved.AddRange(_added);
            _saved.RemoveAll(_removed.Contains);
            var count = _added.Count + _removed.Count;
            _added.Clear();
            _removed.Clear();
            return Task.FromResult(count);
        }
    }

    private sealed class FakeClock(DateTimeOffset now) : TimeProvider
    {
        private DateTimeOffset _now = now;

        public void Advance(TimeSpan by) => _now += by;

        public override DateTimeOffset GetUtcNow() => _now;
    }
}
