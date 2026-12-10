using System.Text.Json;
using System.Text.Json.Serialization;
using Atilen.Infrastructure.Videos;
using Microsoft.Extensions.Configuration;

namespace Atilen.Application.Tests;

// Las reglas de ciclo de vida de los buckets de vídeo (infra/r2/<bucket>.lifecycle.json, que aplica
// infra/r2/Set-R2Lifecycle.ps1) siguen a la configuración del servicio de vídeo: cada entorno pasa los vídeos viejos de su
// carpeta a acceso poco frecuente, no queda ninguna regla de un entorno que ya no usa el bucket y ninguna borra archivos.
// Las del bucket de las copias de seguridad, que sí borran, se prueban en BackupRetentionTests.
public class R2LifecycleTests
{
    private const long Day = 24 * 60 * 60;
    private const string InfrequentAccess = "InfrequentAccess";

    // Antes de un mes el vídeo aún se comprime, se analiza y es cuando más se ve: en acceso poco frecuente se pagaría cada
    // lectura y, si se borrara, el mes entero.
    private const long MinInfrequentAccessAge = 30 * Day;

    // La app descarta sola las subidas caducadas (24 h sin trozos, contadas desde el último). R2 cuenta desde el principio,
    // así que su regla solo recoge lo que se le escape y no puede cortar una subida reanudada al día siguiente: los 7 días
    // de la regla por defecto de R2.
    private const long MinAbortUploadsAge = 7 * Day;

    private static readonly string[] Environments = ["Development", "FakeDatos", "Pilot", "Production"];

    // Un campo mal escrito haría que Cloudflare lo ignorase sin avisar: aquí falla.
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    public static TheoryData<string> EnvironmentNames => new(Environments);

    public static TheoryData<string> Buckets => new(Environments.Select(e => StorageOf(e).Bucket).Distinct(StringComparer.Ordinal));

    public static TheoryData<string> AllBuckets => new(Directory.GetFiles(RulesFolder(), "*.lifecycle.json").Select(BucketOf));

    [Fact]
    public void Every_rules_file_belongs_to_a_video_bucket_or_to_the_backups_one()
    {
        var known = Environments.Select(e => StorageOf(e).Bucket).Append(Backups.BackupRetentionTests.Bucket()).ToHashSet(StringComparer.Ordinal);

        Assert.All(Directory.GetFiles(RulesFolder(), "*.lifecycle.json").Select(BucketOf), bucket => Assert.Contains(bucket, known));
    }

    [Theory]
    [MemberData(nameof(EnvironmentNames))]
    public void Every_environment_moves_its_old_videos_to_infrequent_access(string environment)
    {
        var (bucket, prefix) = StorageOf(environment);

        var rules = RulesOf(bucket).Where(r => r.Enabled && r.Conditions.Prefix == prefix && r.StorageClassTransitions is { Count: > 0 }).ToList();

        var rule = Assert.Single(rules);
        var transition = Assert.Single(rule.StorageClassTransitions!);
        Assert.Equal(InfrequentAccess, transition.StorageClass);
        Assert.True(transition.Condition.MaxAge >= MinInfrequentAccessAge, $"{rule.Id}: a los {transition.Condition.MaxAge / Day} días es pronto.");
    }

    [Theory]
    [MemberData(nameof(Buckets))]
    public void Each_bucket_only_has_rules_for_the_environments_that_use_it(string bucket)
    {
        var folders = Environments.Select(StorageOf).Where(s => s.Bucket == bucket).Select(s => s.Prefix).Order().ToList();

        var withTransitions = RulesOf(bucket).Where(r => r.StorageClassTransitions is { Count: > 0 }).Select(r => r.Conditions.Prefix).Order().ToList();

        Assert.NotEmpty(folders);
        Assert.Equal(folders, withTransitions);
    }

    // La app es la única que borra vídeos: con una regla que borrara archivos, la base y el espacio de cada club contarían
    // vídeos que ya no están.
    [Theory]
    [MemberData(nameof(Buckets))]
    public void No_rule_deletes_files(string bucket) =>
        Assert.All(RulesOf(bucket), rule => Assert.Null(rule.DeleteObjectsTransition));

    [Theory]
    [MemberData(nameof(Buckets))]
    public void Unfinished_uploads_are_aborted_only_after_the_app_has_given_up_on_them(string bucket)
    {
        var rule = Assert.Single(RulesOf(bucket), r => r.AbortMultipartUploadsTransition is not null);

        Assert.True(rule.Enabled);
        Assert.Equal("", rule.Conditions.Prefix);
        Assert.True(rule.AbortMultipartUploadsTransition!.Condition.MaxAge >= MinAbortUploadsAge);
    }

    [Theory]
    [MemberData(nameof(AllBuckets))]
    public void Rules_are_well_formed(string bucket)
    {
        var rules = RulesOf(bucket);

        Assert.Equal(rules.Count, rules.Select(r => r.Id).Distinct(StringComparer.Ordinal).Count());
        Assert.All(rules, rule =>
        {
            Assert.False(string.IsNullOrWhiteSpace(rule.Id));
            Assert.True(rule.Conditions.Prefix.Length == 0 || rule.Conditions.Prefix.EndsWith('/'), $"{rule.Id}: el prefijo es una carpeta, acabada en «/».");
            var conditions = (rule.StorageClassTransitions ?? []).Select(t => t.Condition).ToList();
            if (rule.AbortMultipartUploadsTransition is { } abort) conditions.Add(abort.Condition);
            if (rule.DeleteObjectsTransition is { } delete) conditions.Add(delete.Condition);
            Assert.All(conditions, condition =>
            {
                Assert.Equal("Age", condition.Type);
                Assert.True(condition.MaxAge > 0 && condition.MaxAge % Day == 0, $"{rule.Id}: los plazos van en días enteros (en segundos).");
            });
        });
    }

    private static (string Bucket, string Prefix) StorageOf(string environment)
    {
        var folder = Path.Combine(BackendFolder(), "src", "Atilen.Videos");
        var r2 = new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(folder, "appsettings.json"))
            .AddJsonFile(Path.Combine(folder, $"appsettings.{environment}.json"))
            .Build()
            .GetSection($"{VideoStorageOptions.SectionName}:R2")
            .Get<R2StorageOptions>()!;
        return (r2.Bucket.Trim(), r2.KeyPrefix() ?? throw new InvalidOperationException($"La carpeta de R2 de {environment} no vale."));
    }

    internal static List<LifecycleRule> RulesOf(string bucket)
    {
        var path = Path.Combine(RulesFolder(), $"{bucket}.lifecycle.json");
        Assert.True(File.Exists(path), $"Falta infra/r2/{bucket}.lifecycle.json con las reglas del bucket.");
        return JsonSerializer.Deserialize<LifecycleFile>(File.ReadAllText(path), Json)!.Rules;
    }

    private static string BucketOf(string path) => Path.GetFileName(path)[..^".lifecycle.json".Length];

    internal static string RulesFolder() => Path.Combine(BackendFolder(), "infra", "r2");

    internal static string BackendFolder()
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
            if (File.Exists(Path.Combine(folder.FullName, "Atilen.slnx"))) return folder.FullName;
        throw new DirectoryNotFoundException("No se encuentra la carpeta del backend subiendo desde la de los tests.");
    }

    internal sealed record LifecycleFile(List<LifecycleRule> Rules);

    internal sealed record LifecycleRule(
        string Id,
        bool Enabled,
        RuleConditions Conditions,
        List<StorageClassTransition>? StorageClassTransitions,
        AgeTransition? AbortMultipartUploadsTransition,
        AgeTransition? DeleteObjectsTransition);

    internal sealed record RuleConditions(string Prefix);

    internal sealed record StorageClassTransition(AgeCondition Condition, string StorageClass);

    internal sealed record AgeTransition(AgeCondition Condition);

    internal sealed record AgeCondition(string Type, long MaxAge);
}
