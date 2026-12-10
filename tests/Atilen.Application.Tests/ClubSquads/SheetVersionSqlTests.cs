using Atilen.Application.Common;
using Atilen.Domain.Coaches;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Competitions;
using Atilen.Domain.Matches;
using Atilen.Domain.Performances;
using Atilen.Domain.Players;
using Atilen.Domain.Squads;
using Atilen.Domain.Teams;
using Atilen.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Atilen.Application.Tests.ClubSquads;

// Dos guardados del acta a la vez, después de que los dos hayan comprobado la versión que leyeron (MatchSheetWriter): la
// base solo deja pasar el primero y el segundo recibe el mismo 409 que si lo hubiera visto al comprobar.
public class SheetVersionSqlTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    [LocalSqlFact]
    public async Task Two_saves_of_the_same_line_at_once_do_not_overwrite_each_other()
    {
        await WithSheetAsync(async (options, seeded) =>
        {
            await using var first = new AppDbContext(options);
            await using var second = new AppDbContext(options);
            var mine = await first.Performances.SingleAsync();
            var theirs = await second.Performances.SingleAsync();

            mine.Update(Stats(goals: 2), seeded.Player, seeded.Match, seeded.Editor, Now);
            theirs.Update(Stats(goals: 3), seeded.Player, seeded.Match, seeded.Editor, Now);
            await first.SaveChangesAsync();
            var error = await Assert.ThrowsAsync<ConflictException>(() => second.SaveChangesAsync());

            Assert.Equal(ErrorCode.SheetChangedMeanwhile, error.Code);
            await using var check = new AppDbContext(options);
            var saved = await check.Performances.SingleAsync();
            Assert.Equal(2, saved.Goals);
            Assert.Equal(2, saved.Revision);
        });
    }

    [LocalSqlFact]
    public async Task A_line_changed_while_another_removes_it_stays()
    {
        await WithSheetAsync(async (options, seeded) =>
        {
            await using var first = new AppDbContext(options);
            await using var second = new AppDbContext(options);
            var mine = await first.Performances.SingleAsync();
            second.Remove(await second.Performances.SingleAsync());

            mine.Update(Stats(goals: 2), seeded.Player, seeded.Match, seeded.Editor, Now);
            await first.SaveChangesAsync();
            var error = await Assert.ThrowsAsync<ConflictException>(() => second.SaveChangesAsync());

            Assert.Equal(ErrorCode.SheetChangedMeanwhile, error.Code);
            await using var check = new AppDbContext(options);
            Assert.Equal(2, (await check.Performances.SingleAsync()).Goals);
        });
    }

    [LocalSqlFact]
    public async Task Two_saves_of_the_team_data_at_once_do_not_overwrite_each_other()
    {
        await WithSheetAsync(async (options, seeded) =>
        {
            await using var first = new AppDbContext(options);
            await using var second = new AppDbContext(options);
            var mine = await first.TeamMatchStats.SingleAsync();
            var theirs = await second.TeamMatchStats.SingleAsync();

            mine.Update(seeded.Squad, seeded.Match, seeded.Editor, TeamData(corners: 5), Now);
            theirs.Update(seeded.Squad, seeded.Match, seeded.Editor, TeamData(corners: 7), Now);
            await first.SaveChangesAsync();
            var error = await Assert.ThrowsAsync<ConflictException>(() => second.SaveChangesAsync());

            Assert.Equal(ErrorCode.TeamStatsChangedMeanwhile, error.Code);
            await using var check = new AppDbContext(options);
            Assert.Equal(5, (await check.TeamMatchStats.SingleAsync()).CornersFor);
        });
    }

    private sealed record Seeded(Squad Squad, SquadPlayer Player, Match Match, SquadEditor Editor);

    private static PerformanceStats Stats(int goals) => new(true, 90, goals, 0, 3, 3, 0, 0, 0, 0, 0, false, null);

    private static TeamMatchStatsData TeamData(int corners) => new(55, corners, 2, 10, 4, 5, 2, 1, 0, 9, 11, 0, 0, null);

    private static async Task WithSheetAsync(Func<DbContextOptions<AppDbContext>, Seeded, Task> test)
    {
        var database = $"Atilen_SheetVersion_{Guid.NewGuid():N}";
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(
            $"Server=localhost;Database={database};Integrated Security=True;TrustServerCertificate=True;Connect Timeout=10").Options;
        await using var setup = new AppDbContext(options);
        try
        {
            await setup.Database.MigrateAsync();
            var today = Squad.Today(Now);
            var competition = Competition.Create("Liga del acta", "Primera", CompetitionLevel.Regional, 1, null, "Asturias", null);
            var year = SeasonYear.Create("Temporada del acta", today.AddMonths(-3), today.AddMonths(6));
            var season = competition.AddSeason("Temporada del acta", year.StartsOn, year.EndsOn, null, year.Id);
            var team = Team.Create("CD Acta", "ACT", null);
            var rival = Team.Create("Rival del acta", "RAC", null);
            var coach = Coach.Register(Guid.NewGuid(), "Primer entrenador", Now);
            var editor = SquadEditor.Coach(coach.Id);
            var squad = Squad.Create(team.Id, season.Id, coach.Id, Now);
            var player = squad.AddPlayer("Jugador del acta", Position.Forward, 9, null, Now);
            var match = Match.Schedule(season.Id, 1, team.Id, rival.Id, Now.AddDays(-3), "Campo", null);
            match.RecordResult(2, 1, Now.AddDays(-3).AddHours(2));
            setup.AddRange(competition, year, team, rival, coach, squad, match,
                PlayerMatchPerformance.Record(squad, player, match, editor, Stats(goals: 1), Now),
                TeamMatchStats.Record(squad, match, editor, TeamData(corners: 3), Now));
            await setup.SaveChangesAsync();

            await test(options, new Seeded(squad, player, match, editor));
        }
        finally
        {
            await setup.Database.EnsureDeletedAsync();
        }
    }
}
