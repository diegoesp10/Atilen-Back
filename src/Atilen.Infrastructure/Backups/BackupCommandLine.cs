using Microsoft.Extensions.DependencyInjection;

namespace Atilen.Infrastructure.Backups;

// «dotnet Atilen.Api.dll copias …» (en Docker, docker exec atilen-api-<entorno> dotnet Atilen.Api.dll copias …): ver,
// probar y restaurar las copias con la configuración del entorno, sin arrancar la API. docs/copias-de-seguridad.md.
public static class BackupCommandLine
{
    public const string Command = "copias";

    private const string Usage = """
        Uso: copias <orden> [opciones]
          listar     [--entorno <nombre>]                 Las copias guardadas, de la más antigua a la más reciente.
          probar                                          La prueba de restauración de la última copia (como la semanal).
          restaurar  --copia <fecha|ultima> [--entorno <nombre>] [--sobrescribir] [--como <base>] [--ficheros]
                     Sin --como, cada base vuelve a la suya (con --sobrescribir si ya existe: se pone fuera de línea
                     mientras se restaura). Con --como, la base de la app se restaura al lado con ese nombre.
                     --ficheros devuelve también escudos, fotos, documentos y claves a sus carpetas.
        """;

    public static bool Handles(string[] args) => args.Length > 0 && args[0] == Command;

    public static async Task<int> RunAsync(IServiceProvider services, string[] args, TextWriter output)
    {
        using var cancel = new CancellationTokenSource();
        ConsoleCancelEventHandler stop = (_, e) =>
        {
            e.Cancel = true;
            cancel.Cancel();
        };
        Console.CancelKeyPress += stop;
        try
        {
            var options = Options.Parse(args.Skip(1));
            if (options is null)
            {
                await output.WriteLineAsync(Usage);
                return 2;
            }

            var restorer = services.GetRequiredService<BackupRestorer>();
            void Step(string text) => output.WriteLine($"· {text}");
            switch (options.Order)
            {
                case "listar":
                    var runs = await restorer.ListAsync(options.Environment, cancel.Token);
                    if (runs.Count == 0) await output.WriteLineAsync("No hay ninguna copia guardada.");
                    foreach (var run in runs) await output.WriteLineAsync($"{run.Stamp}  {BackupRetention.Folder(run.Tier),-10} {run.Environment}");
                    return 0;

                case "probar":
                    await WriteReportAsync(output, await restorer.TestAsync(Step, cancel.Token));
                    return 0;

                case "restaurar" when options.Run is not null:
                    var all = await restorer.ListAsync(options.Environment, cancel.Token);
                    var matches = options.Run.Equals("ultima", StringComparison.OrdinalIgnoreCase)
                        ? all.TakeLast(1).ToList()
                        : [.. all.Where(r => r.Stamp.StartsWith(options.Run, StringComparison.OrdinalIgnoreCase))];
                    if (matches.Count != 1)
                    {
                        await output.WriteLineAsync(matches.Count == 0
                            ? $"No hay ninguna copia «{options.Run}» (mira «copias listar»)."
                            : $"«{options.Run}» vale para varias copias: {string.Join(", ", matches.Select(r => r.Stamp))}.");
                        return 1;
                    }
                    await WriteReportAsync(output, await restorer.RestoreAsync(matches[0], options.Replace, options.As, options.Files, Step, cancel.Token));
                    return 0;

                default:
                    await output.WriteLineAsync(Usage);
                    return 2;
            }
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            await output.WriteLineAsync("Cancelado.");
            return 1;
        }
        catch (Exception ex) when (ex is BackupIntegrityException or InvalidOperationException or IOException or Microsoft.Data.SqlClient.SqlException or Amazon.S3.AmazonS3Exception)
        {
            await output.WriteLineAsync($"Error: {ex.Message}");
            return 1;
        }
        finally
        {
            Console.CancelKeyPress -= stop;
        }
    }

    private static async Task WriteReportAsync(TextWriter output, BackupReport report)
    {
        await output.WriteLineAsync(report.Summary);
        foreach (var warning in report.Warnings) await output.WriteLineAsync($"Aviso: {warning}");
    }

    private sealed record Options(string Order, string? Environment, string? Run, bool Replace, string? As, bool Files)
    {
        public static Options? Parse(IEnumerable<string> args)
        {
            using var items = args.GetEnumerator();
            if (!items.MoveNext()) return null;
            var options = new Options(items.Current, null, null, false, null, false);
            while (items.MoveNext())
            {
                var name = items.Current;
                options = name switch
                {
                    "--sobrescribir" => options with { Replace = true },
                    "--ficheros" => options with { Files = true },
                    "--entorno" or "--copia" or "--como" when items.MoveNext() => name switch
                    {
                        "--entorno" => options with { Environment = BackupRuns.EnvironmentSegment(items.Current) },
                        "--copia" => options with { Run = items.Current.Trim() },
                        _ => options with { As = items.Current.Trim() },
                    },
                    _ => null,
                };
                if (options is null) return null;
            }
            // El nombre de la base va también en el de sus archivos: solo letras, números y guiones bajos.
            return options.As is { } database && (database.Length is 0 or > 100 || !database.All(c => char.IsAsciiLetterOrDigit(c) || c == '_'))
                ? null
                : options;
        }
    }
}
