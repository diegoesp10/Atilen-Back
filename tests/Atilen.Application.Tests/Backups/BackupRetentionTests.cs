using Atilen.Infrastructure.Backups;
using Microsoft.Extensions.Configuration;

namespace Atilen.Application.Tests.Backups;

// Cuánto se guarda cada copia: la primera del mes (en hora de España) es mensual, la primera de la semana semanal y el resto
// recientes; y las reglas del bucket (infra/r2/atilen-copias.lifecycle.json) borran cada clase cuando dice la app.
public class BackupRetentionTests
{
    private const string Environment = "production";

    [Fact]
    public void The_first_copy_ever_is_monthly() =>
        Assert.Equal(BackupTier.Monthly, BackupRetention.Classify(At("2026-12-10T03:00:00Z"), []));

    [Fact]
    public void After_the_monthly_one_the_rest_of_its_week_are_recent()
    {
        var existing = new[] { Run(BackupTier.Monthly, "2026-12-01T03:00:00Z") };

        Assert.Equal(BackupTier.Recent, BackupRetention.Classify(At("2026-12-03T09:00:00Z"), existing));
    }

    [Fact]
    public void The_first_copy_of_a_new_week_is_weekly()
    {
        var existing = new[]
        {
            Run(BackupTier.Monthly, "2026-12-01T03:00:00Z"),
            Run(BackupTier.Recent, "2026-12-06T21:00:00Z"),
        };

        // El lunes 7 empieza otra semana.
        Assert.Equal(BackupTier.Weekly, BackupRetention.Classify(At("2026-12-07T03:00:00Z"), existing));
        Assert.Equal(BackupTier.Recent, BackupRetention.Classify(At("2026-12-07T09:00:00Z"), [.. existing, Run(BackupTier.Weekly, "2026-12-07T03:00:00Z")]));
    }

    [Fact]
    public void The_month_changes_at_midnight_in_Spain_not_in_UTC()
    {
        var existing = new[] { Run(BackupTier.Monthly, "2026-11-02T03:00:00Z"), Run(BackupTier.Weekly, "2026-11-30T03:00:00Z") };

        // 23:30 UTC del 30 de noviembre son las 00:30 del 1 de diciembre en Madrid.
        Assert.Equal(BackupTier.Monthly, BackupRetention.Classify(At("2026-11-30T23:30:00Z"), existing));
        Assert.Equal(BackupTier.Recent, BackupRetention.Classify(At("2026-11-30T22:30:00Z"), existing));
    }

    [Fact]
    public void Only_finished_copies_count_and_each_keeps_its_date()
    {
        var run = BackupRun.Create(BackupTier.Weekly, Environment, At("2026-12-07T03:04:05.678Z"));
        var keys = new[]
        {
            run.Key("Atilen.bak.cifrado"),
            run.Key(BackupRuns.ManifestFile),
            "recientes/production/2026-12-08_030000Z/Atilen.bak.cifrado",
            "otra-cosa/production/2026-12-08_030000Z/manifiesto.json",
            "recientes/production/no-es-una-fecha/manifiesto.json",
        };

        var parsed = Assert.Single(BackupRuns.Parse(keys));

        Assert.Equal("semanales/production/2026-12-07_030405Z", parsed.Folder);
        Assert.Equal(At("2026-12-07T03:04:05Z"), parsed.At);
        Assert.Equal(2, BackupRuns.Parse(keys, completeOnly: false).Count);
    }

    [Fact]
    public void The_bucket_rules_delete_each_class_when_the_app_says()
    {
        var rules = R2LifecycleTests.RulesOf(Bucket());

        foreach (var tier in Enum.GetValues<BackupTier>())
        {
            var rule = Assert.Single(rules, r => r.Conditions.Prefix == $"{BackupRetention.Folder(tier)}/");
            Assert.True(rule.Enabled);
            Assert.Null(rule.StorageClassTransitions);
            Assert.Equal((long)BackupRetention.Keep(tier).TotalSeconds, rule.DeleteObjectsTransition!.Condition.MaxAge);
        }

        // Y lo que se quedó a medias de una subida, al día siguiente.
        var abort = Assert.Single(rules, r => r.AbortMultipartUploadsTransition is not null);
        Assert.Equal("", abort.Conditions.Prefix);
        Assert.Equal(4, rules.Count);
    }

    internal static string Bucket() => new ConfigurationBuilder()
        .AddJsonFile(System.IO.Path.Combine(R2LifecycleTests.BackendFolder(), "src", "Atilen.Api", "appsettings.json"))
        .Build()[$"{BackupOptions.SectionName}:Store:R2:Bucket"]!;

    private static DateTimeOffset At(string iso) => DateTimeOffset.Parse(iso, System.Globalization.CultureInfo.InvariantCulture);

    private static BackupRun Run(BackupTier tier, string iso) => BackupRun.Create(tier, Environment, At(iso));
}
