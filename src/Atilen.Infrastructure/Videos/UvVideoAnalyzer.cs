using System.Globalization;
using System.Text;
using Atilen.Application.Abstractions.Videos;
using Atilen.Domain.Videos;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Atilen.Infrastructure.Videos;

// Atilen.Analisis como proceso del sistema, lanzado por el trabajador de análisis en el equipo con la GPU: «uv run
// --frozen tt-analisis analizar …» desde la carpeta del analizador (--frozen: nunca se resuelve ni se reinstala nada a
// mitad de un análisis; lo instala Start-Analyzer.ps1 con «uv sync --frozen»). El avance se lee de las líneas
// «##progreso N» de su salida estándar (--progreso); la salida de error se guarda entera en stderr.txt. Cada vídeo tiene
// su carpeta de salida (la que dice la petición), que se vacía antes de cada pasada. Si el analizador pasa
// InactivityMinutes sin escribir nada se da por colgado y se mata con su árbol.
internal sealed partial class UvVideoAnalyzer(
    IOptions<AnalysisWorkerOptions> options,
    ILogger<UvVideoAnalyzer> logger) : IVideoAnalyzer
{
    public const string ProgressPrefix = "##progreso ";
    public const string StatePrefix = "##estado ";
    public const string LogPrefix = "##hito ";
    public const string PauseCommand = "##pausa";
    public const string ResumeCommand = "##sigue";

    // Código de salida del analizador cuando se le exige GPU (--exigir-gpu) y torch no ve ninguna.
    public const int NoGpuExitCode = 3;

    // Por debajo de esto el vídeo está dañado o cortado: no se da por bueno lo poco que se leyó.
    public const decimal MinReadFramesPct = 50m;

    public const string StderrFile = "stderr.txt";

    // Los dorsales del acta oficial que se le pasan al analizador (--plantillas).
    public const string RosterFile = "plantillas.json";

    private const int StderrTail = 4000;
    private const int MaxLoggedStderrChars = 1024 * 1024;
    private const int DiagnosticsHeadBytes = 16 * 1024;
    private const int DiagnosticsTailBytes = 224 * 1024;

    private static readonly string UserProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    public async Task<VideoAnalysisRun> AnalyzeAsync(VideoAnalysisRequest request, Func<VideoAnalysisUpdate, CancellationToken, Task> report, VideoAnalysisControl control, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        var directory = AnalyzerDirectory(settings);
        var video = request.VideoPath;
        if (!File.Exists(video))
            throw new VideoAnalysisException(VideoAnalysisFailureCause.Setup, "El archivo del vídeo no está en el equipo del analizador.");

        var output = Path.GetFullPath(request.OutputFolder);
        ResetFolder(output);
        if (request.Roster is { } roster)
            await File.WriteAllTextAsync(Path.Combine(output, RosterFile), RosterJson(roster), cancellationToken);

        var arguments = Arguments(video, output, request, settings);
        logger.LogDebug("Analizador: {Uv} {Arguments} (en {Directory})", UvPath(settings), string.Join(' ', arguments), directory);

        // Las rutas de este equipo no van a la app: dirían el usuario de Windows y dónde guarda el trabajador sus archivos.
        Task Report(VideoAnalysisUpdate update, CancellationToken ct) =>
            report(update.Log is { } text ? update with { Log = WithoutLocalPath(text, output) } : update, ct);

        var stderrPath = Path.Combine(output, StderrFile);
        try
        {
            var result = await RunAsync(
                UvPath(settings), arguments, directory, stderrPath,
                TimeSpan.FromMinutes(Math.Max(1, settings.TimeoutMinutes)),
                settings.InactivityMinutes > 0 ? TimeSpan.FromMinutes(settings.InactivityMinutes) : null,
                Report, cancellationToken,
                line => logger.LogDebug("Analizador: {Line}", line),
                control);

            if (result.ExitCode != 0)
                LogStderr(request.VideoId, result.ExitCode, stderrPath);
            if (result.ExitCode == NoGpuExitCode)
                throw new VideoAnalysisException(VideoAnalysisFailureCause.NoGpu, "Este equipo no tiene una GPU que el analizador pueda usar (torch no ve CUDA): el vídeo no se analiza.");
            if (result.ExitCode != 0)
                throw new VideoAnalysisException(VideoAnalysisFailureCause.Crashed, $"El analizador devolvió {result.ExitCode}: {Trim(WithoutLocalPaths(result.StderrTail, directory, output, UserProfile))}");

            return ReadRun(output, OutputKey(request.VideoId));
        }
        catch (VideoAnalysisException ex)
        {
            // Lo que escribió el proceso suele explicar el fallo (la traza de Python, un aviso de CUDA…): va con él.
            var explained = ex.WithDiagnostics(Diagnostics(stderrPath, directory, output));
            if (ReferenceEquals(explained, ex)) throw;
            throw explained;
        }
    }

    public VideoAnalyzerIdentity? Identify()
    {
        try
        {
            return IdentityFrom(File.ReadAllText(Path.Combine(AnalyzerDirectory(options.Value), "tt_analisis", "__init__.py"), Encoding.UTF8));
        }
        catch (Exception ex) when (ex is VideoAnalysisException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    // La salida de error del proceso para el servidor: sin las rutas de este equipo (dirían el usuario de Windows y dónde
    // guarda el trabajador sus archivos) y, si es muy larga, su principio y su final. null si no escribió nada.
    internal static string? Diagnostics(string stderrPath, string analyzerDirectory, string outputFolder)
    {
        string text;
        try
        {
            if (!File.Exists(stderrPath)) return null;
            text = ReadEnds(stderrPath, DiagnosticsHeadBytes, DiagnosticsTailBytes);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }

        var clean = VideoAnalysisDiagnostics.Clip(WithoutLocalPaths(text, analyzerDirectory, outputFolder, UserProfile));
        return clean.Length == 0 ? null : clean;
    }

    // La carpeta de salida, la del analizador y la del usuario, por nombres que no dicen de quién es el equipo.
    internal static string WithoutLocalPaths(string text, string analyzerDirectory, string outputFolder, string userProfile)
    {
        var result = text;
        foreach (var (path, alias) in new[] { (outputFolder, "<salida>"), (analyzerDirectory, "<analizador>"), (userProfile, "~") })
        {
            var trimmed = path.TrimEnd('\\', '/');
            // Una ruta demasiado corta (C:\) cambiaría cualquier cosa.
            if (trimmed.Length > 3) result = result.Replace(trimmed, alias, StringComparison.OrdinalIgnoreCase);
        }
        return result;
    }

    // Sin cargar en memoria una salida enorme (un aviso repetido en cada fotograma): el principio y el final del fichero.
    private static string ReadEnds(string path, int headBytes, int tailBytes)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        if (file.Length <= headBytes + tailBytes)
        {
            using var reader = new StreamReader(file, Encoding.UTF8);
            return reader.ReadToEnd();
        }

        var head = new byte[headBytes];
        file.ReadExactly(head);
        var tail = new byte[tailBytes];
        file.Seek(-tailBytes, SeekOrigin.End);
        file.ReadExactly(tail);
        var skipped = file.Length - headBytes - tailBytes;
        return string.Concat(Encoding.UTF8.GetString(head), $"\n\n[… {skipped.ToString(CultureInfo.InvariantCulture)} bytes sin leer …]\n\n", Encoding.UTF8.GetString(tail));
    }

    private static void ResetFolder(string folder)
    {
        if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        Directory.CreateDirectory(folder);
    }

    // La salida de error completa queda en el log cuando el analizador falla (y siempre en stderr.txt de su carpeta).
    private void LogStderr(Guid videoId, int exitCode, string path)
    {
        string text;
        try
        {
            text = File.Exists(path) ? File.ReadAllText(path, Encoding.UTF8) : "";
        }
        catch (IOException ex)
        {
            text = $"(no se pudo leer {path}: {ex.Message})";
        }
        if (text.Length > MaxLoggedStderrChars) text = $"(…recortado: los últimos {MaxLoggedStderrChars} caracteres; entero en {path})\n" + text[^MaxLoggedStderrChars..];
        logger.LogError("Analizador del vídeo {Video}: terminó con el código {ExitCode}. Salida de error (también en {File}):\n{Stderr}",
            videoId, exitCode, path, text.Length > 0 ? text : "(vacía)");
    }

    private static string Trim(string text)
    {
        var compact = text.ReplaceLineEndings(" ").Trim();
        return compact.Length > 600 ? compact[^600..] : compact;
    }
}
