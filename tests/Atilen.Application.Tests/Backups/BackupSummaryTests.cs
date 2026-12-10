using System.Globalization;
using Atilen.Infrastructure.Backups;

namespace Atilen.Application.Tests.Backups;

public class BackupSummaryTests
{
    [Theory]
    [InlineData(0.2, "1 s")]
    [InlineData(6.4, "6 s")]
    [InlineData(59.4, "59 s")]
    [InlineData(60, "1 min")]
    [InlineData(150, "3 min")]
    public void The_duration_is_in_seconds_until_it_reaches_a_minute(double seconds, string expected) =>
        Assert.Equal(expected, BackupText.Duration(TimeSpan.FromSeconds(seconds)));

    [Theory]
    [InlineData(10L, "1 KB")]
    [InlineData(5L * 1024, "5 KB")]
    [InlineData(163L * 1024 * 1024, "163 MB")]
    [InlineData(3L * 1024 * 1024 * 1024 / 2, "1,5 GB")]
    public void Sizes_are_written_in_spanish(long bytes, string expected) =>
        Assert.Equal(expected, BackupText.Size(bytes));

    [Fact]
    public void Counts_and_dates_are_written_in_spanish_whatever_the_process_culture()
    {
        var previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        try
        {
            Assert.Equal("98.235", BackupText.Count(98_235));
            Assert.Equal("10 dic 2026, 16:20", BackupText.Date(new DateTimeOffset(2026, 12, 10, 15, 20, 50, TimeSpan.Zero)));
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }
}
