using System.Security.Cryptography;
using Atilen.Infrastructure.Backups;

namespace Atilen.Application.Tests.Backups;

// Con las copias mal configuradas la API no arranca; en Production, tampoco sin ellas o con ellas en el mismo equipo.
public class BackupOptionsTests
{
    [Fact]
    public void Off_is_fine_except_in_production()
    {
        var options = new BackupOptions();

        Assert.Null(options.Problem(production: false));
        Assert.Contains("obligatorias", options.Problem(production: true));
    }

    [Fact]
    public void A_folder_store_is_enough_outside_production()
    {
        var options = Valid();

        Assert.Null(options.Problem(production: false));
        Assert.Contains("r2", options.Problem(production: true));
    }

    [Fact]
    public void Production_needs_the_bucket_key()
    {
        var options = Valid();
        options.Store.Provider = BackupOptions.R2Store;
        options.Store.R2 = new() { AccountId = "325734ee1965fcce5ccc91ce1569f5ab", Bucket = "atilen-copias" };

        Assert.Contains("AccessKeyId", options.Problem(production: true));

        options.Store.R2.AccessKeyId = "id";
        options.Store.R2.SecretAccessKey = "secreto";
        Assert.Null(options.Problem(production: true));
    }

    [Theory]
    [InlineData("")]
    [InlineData("no-es-base64")]
    [InlineData("AAAA")]
    public void The_key_has_to_be_32_bytes_in_base64(string key)
    {
        var options = Valid();
        options.EncryptionKey = key;

        Assert.Contains("EncryptionKey", options.Problem(production: false));
    }

    [Fact]
    public void The_store_folder_cannot_be_the_working_folder()
    {
        var options = Valid();
        options.Store.Folder = options.WorkDirectory + Path.DirectorySeparatorChar;

        Assert.Contains("Store:Folder", options.Problem(production: false));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(25)]
    public void The_interval_is_between_one_hour_and_a_day(int hours)
    {
        var options = Valid();
        options.IntervalHours = hours;

        Assert.Contains("IntervalHours", options.Problem(production: false));
    }

    [Fact]
    public void The_restore_test_needs_a_real_time()
    {
        var options = Valid();
        options.RestoreTest.At = "a las cinco";

        Assert.Contains("RestoreTest:At", options.Problem(production: false));
    }

    private static BackupOptions Valid()
    {
        var work = Path.Combine(Path.GetTempPath(), "atilen-copias");
        return new BackupOptions
        {
            Enabled = true,
            SqlDirectory = work,
            WorkDirectory = work,
            EncryptionKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(BackupCipher.KeySize)),
            Store = new BackupStoreOptions { Provider = BackupOptions.FolderStore, Folder = Path.Combine(work, "almacen") },
        };
    }
}
