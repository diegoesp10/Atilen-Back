using Atilen.Infrastructure.Backups;

namespace Atilen.Application.Tests.Backups;

public class BackupHealthTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 13, 12, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Interval = TimeSpan.FromHours(6);

    private static List<string> Problems(DateTimeOffset? first, DateTimeOffset? last, BackupTestRun? test, bool testEnabled = true) =>
        BackupHealthCheck.Problems(new BackupHistory(first, last, test), Interval, testEnabled, Now);

    [Fact]
    public void Recent_copies_with_a_recent_test_are_healthy()
    {
        Assert.Empty(Problems(Now.AddDays(-30), Now.AddHours(-2), new BackupTestRun(Now.AddDays(-3), Failed: false)));
        Assert.Empty(Problems(Now.AddDays(-2), Now.AddHours(-12).AddMinutes(-59), test: null));
    }

    [Fact]
    public void Without_a_copy_or_with_an_old_one_it_says_so()
    {
        Assert.Equal("todavía no hay ninguna copia correcta", Assert.Single(Problems(null, null, null)));
        Assert.Equal("la última copia correcta es de hace 14 h", Assert.Single(Problems(Now.AddDays(-2), Now.AddHours(-14), test: null)));
    }

    [Fact]
    public void A_failed_old_or_missing_restore_test_is_a_problem()
    {
        Assert.Equal("la última prueba de restauración falló",
            Assert.Single(Problems(Now.AddDays(-30), Now.AddHours(-1), new BackupTestRun(Now.AddDays(-1), Failed: true))));
        Assert.Equal("la última prueba de restauración es de hace 9 días",
            Assert.Single(Problems(Now.AddDays(-30), Now.AddHours(-1), new BackupTestRun(Now.AddDays(-9), Failed: false))));
        Assert.Equal("nunca se ha probado a restaurar una copia",
            Assert.Single(Problems(Now - BackupHealthCheck.TestAge - TimeSpan.FromHours(1), Now.AddHours(-1), test: null)));
    }

    [Fact]
    public void Without_the_weekly_test_only_the_copies_count() =>
        Assert.Empty(Problems(Now.AddDays(-30), Now.AddHours(-1), new BackupTestRun(Now.AddDays(-1), Failed: true), testEnabled: false));
}
