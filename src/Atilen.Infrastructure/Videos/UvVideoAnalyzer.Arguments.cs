using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Atilen.Application.Abstractions.Videos;
using Atilen.Domain.OfficialSheets;
using Atilen.Domain.Videos;

namespace Atilen.Infrastructure.Videos;

internal sealed partial class UvVideoAnalyzer
{
    // Como queda apuntada la carpeta de salida en el análisis: relativa a la del trabajador (o a la de los vídeos, si
    // escribe en el volumen compartido).
    internal static string OutputKey(Guid videoId) => $"analysis/{videoId:N}";

    // uv run --frozen tt-analisis analizar <vídeo> --salida <carpeta> --equipos "<nuestro>,<rival>" [--campo LxA] --sin-clips
    internal static IReadOnlyList<string> Arguments(string video, string output, VideoAnalysisRequest request, AnalysisWorkerOptions settings)
    {
        var args = new List<string>
        {
            "run", "--frozen", "tt-analisis", "analizar", video,
            "--salida", output,
            "--equipos", $"{TeamName(request.OurTeam)},{TeamName(request.RivalTeam)}",
            "--sin-clips", "--progreso",
        };
        if (request.Roster is not null)
            args.AddRange(["--plantillas", Path.Combine(output, RosterFile)]);
        if (request is { PitchLengthM: { } length, PitchWidthM: { } width })
            args.AddRange(["--campo", string.Create(CultureInfo.InvariantCulture, $"{length:0.#}x{width:0.#}")]);
        if (!string.IsNullOrWhiteSpace(settings.Segment))
            args.AddRange(["--segmento", settings.Segment.Trim()]);
        if (!string.IsNullOrWhiteSpace(settings.Camera))
            args.AddRange(["--camara", settings.Camera.Trim()]);
        if (settings.RequireGpu)
            args.Add("--exigir-gpu");
        return args;
    }

    // {"parte", "minutos_parte", "equipos": [{"lado", "nombre", "jugadores": [{"dorsal", "nombre", "titular", "entra", "sale", "goles"}]}],
    //  "resultado": {"local", "visitante"}, "goles": [{"lado", "minuto", "descuento"}]}; sin acta cerrada, sin resultado ni goles.
    internal static string RosterJson(VideoAnalysisRoster roster) => JsonSerializer.Serialize(new
    {
        parte = roster.Part switch { VideoPart.FirstHalf => "primera", VideoPart.SecondHalf => "segunda", _ => "partido" },
        minutos_parte = roster.HalfMinutes,
        equipos = roster.Teams.Select(t => new
        {
            lado = Side(t.Side),
            nombre = t.Name,
            jugadores = t.Players.Select(p => new { dorsal = p.ShirtNumber, nombre = p.Name, titular = p.Started, entra = p.MinuteIn, sale = p.MinuteOut, goles = p.Goals }),
        }),
        resultado = roster.Score is { } score ? new { local = score.Home, visitante = score.Away } : null,
        goles = (roster.Goals ?? []).Select(g => new { lado = Side(g.ScoringSide), minuto = g.Minute, descuento = g.ExtraMinute }),
    });

    private static string Side(MatchSide side) => side == MatchSide.Away ? "visitante" : "local";

    // Los nombres van separados por coma en --equipos.
    private static string TeamName(string name) => name.Replace(',', ' ').Trim();

    private static string AnalyzerDirectory(AnalysisWorkerOptions settings)
    {
        if (string.IsNullOrWhiteSpace(settings.Directory))
            throw new VideoAnalysisException(VideoAnalysisFailureCause.Setup, "No está configurada la carpeta del analizador de vídeo (AnalysisWorker:Directory).");

        var directory = Path.GetFullPath(Environment.ExpandEnvironmentVariables(settings.Directory));
        if (!File.Exists(Path.Combine(directory, "pyproject.toml")))
            throw new VideoAnalysisException(VideoAnalysisFailureCause.Setup, $"No se encuentra el analizador de vídeo en {directory} (AnalysisWorker:Directory).");
        return directory;
    }

    private static string UvPath(AnalysisWorkerOptions settings) => Environment.ExpandEnvironmentVariables(settings.UvPath);

    private static Process Start(string fileName, IReadOnlyList<string> arguments, string workingDirectory)
    {
        var info = new ProcessStartInfo(fileName)
        {
            WorkingDirectory = workingDirectory,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var argument in arguments) info.ArgumentList.Add(argument);
        // La salida de Python, en UTF-8 y sin retener (cada línea de avance llega en cuanto se escribe).
        info.Environment["PYTHONUTF8"] = "1";
        info.Environment["PYTHONIOENCODING"] = "utf-8";
        info.Environment["PYTHONUNBUFFERED"] = "1";

        try
        {
            return Process.Start(info) ?? throw new VideoAnalysisException(VideoAnalysisFailureCause.Setup, $"No se pudo arrancar {fileName}.");
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            throw new VideoAnalysisException(VideoAnalysisFailureCause.Setup, $"No se encuentra uv ({fileName}): instálalo o indica su ruta en AnalysisWorker:UvPath. {ex.Message}");
        }
    }
}
