using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Atilen.Infrastructure.Backups;

// Una base que entra en la copia. Role dice cuál es («app», la del entorno; «real-data», la de datos reales) para
// devolverla a su sitio al restaurar aunque se llame distinto (otro entorno, otro servidor).
internal sealed record BackupDatabase(string Role, string Name, string ConnectionString)
{
    public const string App = "app";
    public const string RealData = "real-data";
}

// Qué entra en las copias de este entorno y dónde se trabaja: sus bases (la del entorno y, si toca, la de datos reales),
// sus carpetas de ficheros y la carpeta de las copias, vista por la API y por SQL Server.
internal sealed class BackupTargets
{
    public BackupTargets(IConfiguration configuration, IOptions<BackupOptions> options, IHostEnvironment environment)
    {
        var settings = options.Value;
        // ConnectionStrings:Backup, si está: un login aparte con permiso para copiar y restaurar bases, para que el de la
        // app no lo necesite. Sin ella, el de cada base.
        var backupLogin = configuration.GetConnectionString("Backup");
        var databases = new List<BackupDatabase>();
        Add(BackupDatabase.App, configuration.GetConnectionString("Default"));
        if (settings.IncludeRealData) Add(BackupDatabase.RealData, configuration.GetConnectionString("RealData"));

        Databases = databases;
        Sources = BackupFileArchive.Sources(settings, configuration["DataProtection:KeysDirectory"]);
        Excluded = BackupFileArchive.Excluded(settings);
        Environment = BackupRuns.EnvironmentSegment(environment.EnvironmentName);
        WorkDirectory = settings.WorkDirectory;
        SqlDirectory = settings.SqlDirectory;

        void Add(string role, string? connectionString)
        {
            if (string.IsNullOrWhiteSpace(connectionString)) return;
            var name = SqlServerBackups.DatabaseOf(connectionString);
            if (name.Length == 0 || databases.Any(d => d.Name.Equals(name, StringComparison.OrdinalIgnoreCase))) return;
            var login = string.IsNullOrWhiteSpace(backupLogin)
                ? connectionString
                : new SqlConnectionStringBuilder(backupLogin) { InitialCatalog = name }.ConnectionString;
            databases.Add(new BackupDatabase(role, name, login));
        }
    }

    public IReadOnlyList<BackupDatabase> Databases { get; }

    public IReadOnlyList<BackupSource> Sources { get; }

    public IReadOnlyList<string> Excluded { get; }

    public string Environment { get; }

    public string WorkDirectory { get; }

    public string SqlDirectory { get; }

    // Una ruta dentro de la carpeta de las copias, vista por la API.
    public string Work(params string[] parts) => Path.Combine([Path.GetFullPath(WorkDirectory), .. parts]);

    // Un archivo de la raíz de la carpeta vista por SQL Server, con el separador de su sistema (un SQL Server de Windows con
    // la API en Linux). SQL Server solo escribe y lee en la raíz: en Docker es otro usuario, en otro contenedor, y la API
    // no le crea subcarpetas.
    public string Sql(string file)
    {
        var separator = SqlDirectory.Contains('\\') ? '\\' : '/';
        return SqlDirectory.TrimEnd('/', '\\') + separator + file;
    }

    public BackupDatabase? Find(string role) => Databases.FirstOrDefault(d => d.Role == role);
}
