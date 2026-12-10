using System.Diagnostics;
using System.Security.Cryptography;
using Atilen.Infrastructure.Backups;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Options = Microsoft.Extensions.Options.Options;

namespace Atilen.Application.Tests.Backups;

// El ciclo entero contra el SQL Server local, con una base y unas carpetas creadas solo para la prueba: copia, prueba de
// restauración, restauración al lado y encima, y una copia dañada que la prueba descubre.
public sealed class BackupSqlTests : IDisposable
{
    private const int Rows = 25;

    private readonly string _database = $"Atilen_Copias_{Guid.NewGuid():N}";
    private readonly string _root = Directory.CreateTempSubdirectory("atilen-copias-").FullName;

    [LocalSqlFact]
    public async Task A_copy_is_restored_checked_and_cleaned_up()
    {
        var work = Directory.CreateDirectory(Path.Combine(_root, "carpeta")).FullName;
        await GrantSqlServerAsync(work);
        WriteFile("api/data/crests/1.png", "escudo");
        WriteFile("api/data/videos/trabajo.mp4", "vídeo a medio comprimir");
        WriteFile("api/keys/key-1.xml", "clave");
        await ExecuteAsync("master", $"CREATE DATABASE [{_database}];");
        await ExecuteAsync(_database, $"""
            CREATE TABLE dbo.__EFMigrationsHistory (MigrationId nvarchar(150) NOT NULL PRIMARY KEY, ProductVersion nvarchar(32) NOT NULL);
            INSERT dbo.__EFMigrationsHistory VALUES (N'20261210143354_SimpleRecovery', N'10.0.16');
            CREATE TABLE dbo.Partidos (Id int NOT NULL PRIMARY KEY, Local nvarchar(50) NOT NULL);
            INSERT dbo.Partidos SELECT TOP ({Rows}) ROW_NUMBER() OVER (ORDER BY (SELECT 1)), N'Equipo' FROM sys.all_objects;
            """);

        var options = Options.Create(new BackupOptions
        {
            Enabled = true,
            SqlDirectory = work,
            WorkDirectory = work,
            Files = [Path.Combine(_root, "api", "data")],
            ExcludeFiles = [Path.Combine(_root, "api", "data", "videos")],
            EncryptionKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(BackupCipher.KeySize)),
            Store = new BackupStoreOptions { Provider = BackupOptions.FolderStore, Folder = Path.Combine(_root, "almacen") },
        });
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Default"] = Connection(_database),
            ["DataProtection:KeysDirectory"] = Path.Combine(_root, "api", "keys"),
        }).Build();
        var targets = new BackupTargets(configuration, options, new TestEnvironment());
        var store = new FolderBackupStore(options.Value.Store.Folder);
        using var gate = new BackupGate();
        var runner = new BackupRunner(targets, store, gate, options, TimeProvider.System, NullLogger<BackupRunner>.Instance);
        var restorer = new BackupRestorer(targets, store, gate, options, NullLogger<BackupRestorer>.Instance);
        var steps = new List<string>();

        var copy = await runner.RunAsync(steps.Add, CancellationToken.None);

        Assert.StartsWith("Copia mensual: 1 base", copy.Summary);
        Assert.Contains("2 ficheros", copy.Summary);
        Assert.Empty(copy.Warnings);
        Assert.Contains($"Copiando la base {_database}", steps);
        Assert.Empty(Directory.EnumerateFiles(work, "*", SearchOption.AllDirectories));
        var run = Assert.Single(await restorer.ListAsync(null, CancellationToken.None));
        Assert.Equal(BackupTier.Monthly, run.Tier);

        var tested = await restorer.TestAsync(steps.Add, CancellationToken.None);

        Assert.Contains("restaurada y comprobada", tested.Summary);
        Assert.Contains("y 2 ficheros", tested.Summary);
        Assert.False(await SqlServerBackups.ExistsAsync(Connection("master"), _database + BackupRestorer.TestSuffix, CancellationToken.None));

        // Al lado, para mirar: la de verdad ni se toca.
        var beside = await restorer.RestoreAsync(run, replace: false, asName: _database + "_Al_lado", files: false, steps.Add, CancellationToken.None);
        Assert.Contains(_database + "_Al_lado", beside.Summary);
        Assert.Equal(Rows, await CountAsync(_database + "_Al_lado"));

        // Encima, con la base en uso y sin --sobrescribir no; con él, vuelve a como estaba, y los ficheros también.
        await ExecuteAsync(_database, "DELETE TOP (10) FROM dbo.Partidos;");
        File.Delete(Path.Combine(_root, "api", "data", "crests", "1.png"));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            restorer.RestoreAsync(run, replace: false, asName: null, files: false, steps.Add, CancellationToken.None));
        await using (var open = new SqlConnection(Connection(_database)))
        {
            await open.OpenAsync();
            await restorer.RestoreAsync(run, replace: true, asName: null, files: true, steps.Add, CancellationToken.None);
        }
        Assert.Equal(Rows, await CountAsync(_database));
        Assert.Equal("escudo", await File.ReadAllTextAsync(Path.Combine(_root, "api", "data", "crests", "1.png")));

        // Un byte cambiado en el almacén: la prueba lo descubre antes de restaurar nada.
        var stored = Path.Combine(options.Value.Store.Folder, run.Folder.Replace('/', Path.DirectorySeparatorChar), $"{_database}.bak{BackupRunner.Encrypted}");
        var bytes = await File.ReadAllBytesAsync(stored);
        bytes[^100] ^= 0x01;
        await File.WriteAllBytesAsync(stored, bytes);
        var damaged = await Assert.ThrowsAsync<BackupIntegrityException>(() => restorer.TestAsync(steps.Add, CancellationToken.None));
        Assert.Contains("SHA-256", damaged.Message);
    }

    [Fact]
    public void A_restored_database_has_to_match_its_index()
    {
        var expected = new BackupManifestDatabase(BackupDatabase.App, "Atilen", "Atilen.bak.cifrado", 1, 1, "", "20261210_Ultima",
            new Dictionary<string, long> { ["dbo.Partidos"] = 500, ["dbo.Correos"] = 3, ["dbo.Clubes"] = 40 });

        Assert.Empty(BackupRestorer.Compare(expected, new DatabaseContents(
            new Dictionary<string, long> { ["dbo.Partidos"] = 501, ["dbo.Correos"] = 0, ["dbo.Clubes"] = 40 }, "20261210_Ultima")));
        Assert.Equal(
            ["última migración 20261201_Anterior en vez de 20261210_Ultima", "dbo.Partidos vacía (tenía 500 filas)", "falta la tabla dbo.Clubes"],
            BackupRestorer.Compare(expected, new DatabaseContents(
                new Dictionary<string, long> { ["dbo.Partidos"] = 0, ["dbo.Correos"] = 3 }, "20261201_Anterior")));
    }

    public void Dispose()
    {
        foreach (var name in new[] { _database, _database + "_Al_lado", _database + BackupRestorer.TestSuffix })
        {
            try
            {
                ExecuteAsync("master", $"""
                    IF DB_ID(N'{name}') IS NOT NULL
                    BEGIN
                        ALTER DATABASE [{name}] SET ONLINE;
                        ALTER DATABASE [{name}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
                        DROP DATABASE [{name}];
                    END
                    """).GetAwaiter().GetResult();
            }
            catch (SqlException)
            {
                // Sin SQL Server local (la prueba se salta), no hay nada que borrar.
            }
        }
        Directory.Delete(_root, recursive: true);
    }

    // SQL Server escribe y lee los .bak con su propia cuenta de servicio: en la carpeta temporal de la prueba hay que darle
    // permiso.
    private static async Task GrantSqlServerAsync(string folder)
    {
        string account;
        await using (var connection = new SqlConnection(Connection("master")))
        {
            await connection.OpenAsync();
            await using var command = new SqlCommand(
                "SELECT TOP (1) service_account FROM sys.dm_server_services WHERE servicename LIKE N'SQL Server (%';", connection);
            account = (string)(await command.ExecuteScalarAsync())!;
        }
        using var icacls = Process.Start(new ProcessStartInfo("icacls", [folder, "/grant", $"{account}:(OI)(CI)M"])
        {
            RedirectStandardOutput = true,
            UseShellExecute = false,
        })!;
        await icacls.WaitForExitAsync();
        Assert.Equal(0, icacls.ExitCode);
    }

    private static string Connection(string database) =>
        $"Server=localhost;Database={database};Integrated Security=True;TrustServerCertificate=True;Connect Timeout=10;Pooling=False";

    private static async Task ExecuteAsync(string database, string sql)
    {
        await using var connection = new SqlConnection(Connection(database));
        await connection.OpenAsync();
        await using var command = new SqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    private static async Task<int> CountAsync(string database)
    {
        await using var connection = new SqlConnection(Connection(database));
        await connection.OpenAsync();
        await using var command = new SqlCommand("SELECT COUNT(*) FROM dbo.Partidos;", connection);
        return (int)(await command.ExecuteScalarAsync())!;
    }

    private void WriteFile(string relative, string content)
    {
        var path = Path.Combine(_root, relative.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }

    private sealed class TestEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Development";
        public string ApplicationName { get; set; } = "Atilen.Tests";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
