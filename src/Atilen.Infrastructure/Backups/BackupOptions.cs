using System.Globalization;
using Atilen.Infrastructure.Storage;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Atilen.Infrastructure.Backups;

// Copias de seguridad (sección Backup de appsettings.{Entorno}.json; docs/copias-de-seguridad.md): cada pocas horas, una
// copia completa de la base del entorno y de la de datos reales y los ficheros (escudos, fotos, documentos y claves),
// comprimida, cifrada y guardada fuera del servidor; y cada semana, la prueba de que la última se puede restaurar.
// Los secretos (la clave de cifrado y la del bucket) nunca van en el repositorio: TT_BACKUP_* del .env del entorno.
public sealed class BackupOptions
{
    public const string SectionName = "Backup";
    public const string FolderStore = "folder";
    public const string R2Store = "r2";

    public bool Enabled { get; set; }

    // Cada cuántas horas se hace una copia: lo más que se perdería si se perdiera el servidor.
    public int IntervalHours { get; set; } = 6;

    // La carpeta de las copias vista por SQL Server, que es quien escribe y lee los .bak: en el contenedor de la base,
    // /var/opt/mssql/backup; con el SQL Server de Windows, la carpeta de Windows.
    public string SqlDirectory { get; set; } = "";

    // La misma carpeta vista por la API (en Docker, /backups). Fuera de Docker, la misma que SqlDirectory.
    public string WorkDirectory { get; set; } = "";

    // También la base de datos reales, que comparten los entornos de un mismo equipo: con que la copie uno basta.
    public bool IncludeRealData { get; set; } = true;

    // Carpetas de ficheros que entran en la copia, relativas a la de la API, y las que se quedan fuera (la de trabajo de
    // la compresión de vídeos, que van a R2). Las claves de Data Protection (DataProtection:KeysDirectory) entran solas.
    public List<string> Files { get; set; } = [];

    public List<string> ExcludeFiles { get; set; } = [];

    // Clave de cifrado: 32 bytes en base64 (TT_BACKUP_KEY). Sin ella ninguna copia se puede leer: hay que guardarla
    // también fuera del servidor (en el gestor de contraseñas).
    public string EncryptionKey { get; set; } = "";

    // A quién se avisa por correo si una copia o su prueba fallan (TT_BACKUP_ALERT_EMAIL); vacío, sin correo. El fallo
    // queda siempre en /jobs.
    public string AlertEmail { get; set; } = "";

    public BackupRestoreTestOptions RestoreTest { get; set; } = new();

    public BackupStoreOptions Store { get; set; } = new();

    public TimeSpan Interval => TimeSpan.FromHours(IntervalHours);

    public byte[] Key() => Convert.FromBase64String(EncryptionKey.Trim());

    // Por qué no se puede arrancar con esta configuración; null si se puede. En Production las copias son obligatorias y
    // van fuera del servidor (R2).
    public string? Problem(bool production)
    {
        if (!Enabled) return production ? "en Production las copias de seguridad son obligatorias (Backup:Enabled)" : null;
        if (IntervalHours is < 1 or > 24) return "Backup:IntervalHours tiene que estar entre 1 y 24";
        if (string.IsNullOrWhiteSpace(SqlDirectory)) return "falta Backup:SqlDirectory, la carpeta de las copias vista por SQL Server";
        if (string.IsNullOrWhiteSpace(WorkDirectory)) return "falta Backup:WorkDirectory, la carpeta de las copias vista por la API";
        if (!ValidKey()) return "Backup:EncryptionKey tiene que ser una clave de 32 bytes en base64 (TT_BACKUP_KEY)";
        if (!string.IsNullOrWhiteSpace(AlertEmail) && !AlertEmail.Contains('@')) return "Backup:AlertEmail no es una dirección de correo";
        if (!TimeOnly.TryParse(RestoreTest.At, CultureInfo.InvariantCulture, out _)) return "Backup:RestoreTest:At tiene que ser una hora («05:00»)";
        if (production && Store.Provider != R2Store) return "en Production las copias van fuera del servidor: Backup:Store:Provider = r2";
        return Store.Provider switch
        {
            // Las reglas del bucket borran cada copia por la carpeta de su clase («recientes/»…): sin carpeta delante.
            R2Store when Store.R2.KeyPrefix() is not "" => "Backup:Store:R2:Prefix tiene que ir vacío: las reglas del bucket borran por la carpeta de cada clase de copia",
            R2Store => Store.R2.Problem("Backup:Store:R2"),
            FolderStore when string.IsNullOrWhiteSpace(Store.Folder) => "falta Backup:Store:Folder, la carpeta donde se guardan las copias",
            FolderStore when SamePath(Store.Folder, WorkDirectory) => "Backup:Store:Folder no puede ser la carpeta de trabajo de las copias",
            FolderStore => null,
            _ => $"Backup:Store:Provider tiene que ser «{FolderStore}» o «{R2Store}»",
        };
    }

    private bool ValidKey()
    {
        Span<byte> buffer = stackalloc byte[64];
        return Convert.TryFromBase64String(EncryptionKey.Trim(), buffer, out var written) && written == BackupCipher.KeySize;
    }

    private static bool SamePath(string a, string b) =>
        string.Equals(Path.GetFullPath(a).TrimEnd('/', '\\'), Path.GetFullPath(b).TrimEnd('/', '\\'), StringComparison.OrdinalIgnoreCase);
}

public sealed class BackupRestoreTestOptions
{
    public bool Enabled { get; set; } = true;

    // Día y hora (de España) de la prueba semanal: lejos de las horas de uso.
    public DayOfWeek Day { get; set; } = DayOfWeek.Sunday;

    public string At { get; set; } = "05:00";
}

// Dónde quedan las copias: «r2», un bucket de Cloudflare R2 en la UE solo para ellas, con su clave (lo que vale en
// publicación); o «folder», otra carpeta (otro disco, una unidad de red), para el piloto en un equipo o para probar.
public sealed class BackupStoreOptions
{
    public string Provider { get; set; } = BackupOptions.FolderStore;

    public string Folder { get; set; } = "";

    public R2BucketOptions R2 { get; set; } = new();
}

// Con las copias mal configuradas la API no arranca: mejor eso que descubrir el día que hacen falta que no había ninguna.
internal sealed class BackupOptionsValidator(IHostEnvironment environment) : IValidateOptions<BackupOptions>
{
    public ValidateOptionsResult Validate(string? name, BackupOptions options) =>
        options.Problem(environment.IsProduction()) is { } problem
            ? ValidateOptionsResult.Fail(problem)
            : ValidateOptionsResult.Success;
}
