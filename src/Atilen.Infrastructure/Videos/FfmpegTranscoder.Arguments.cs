using System.Globalization;
using Atilen.Application.Abstractions.Videos;

namespace Atilen.Infrastructure.Videos;

internal sealed partial class FfmpegTranscoder
{
    // Un tramo del vídeo como MP4 propio: se salta hasta start sin leer lo anterior (por la red, solo los rangos de ese
    // trozo) y se recodifica para empezar en el fotograma exacto. Como mucho a MaxHeight, sin agrandar lo que venga más
    // pequeño; un fotograma clave cada 2 s para saltar fino; índice al principio para empezar a verlo enseguida.
    internal static IReadOnlyList<string> ClipArguments(string source, string output, TranscodeProfile profile, double start, double seconds)
    {
        var args = new List<string> { "-y", "-nostdin", "-hide_banner", "-loglevel", "error", "-nostats", "-progress", "pipe:1" };
        args.AddRange(NetworkInput(source));
        args.AddRange(["-ss", start.ToString("0.###", CultureInfo.InvariantCulture), "-i", source]);
        args.AddRange(["-t", seconds.ToString("0.###", CultureInfo.InvariantCulture)]);
        args.AddRange(["-map", "0:v:0", "-map", "0:a:0?", "-sn", "-dn"]);
        if (profile.MaxHeight is { } height) args.AddRange(["-vf", $"scale=-2:'min({height},ih)'"]);
        args.AddRange(
        [
            "-c:v", "libx264", "-preset", profile.Preset, "-crf", profile.Crf.ToString(CultureInfo.InvariantCulture),
            "-profile:v", "high", "-pix_fmt", "yuv420p", "-g", "50",
            "-c:a", "aac", "-b:a", $"{profile.AudioKbps}k", "-ac", "2",
            "-movflags", "+faststart", "-f", "mp4", output,
        ]);
        return args;
    }

    internal static IReadOnlyList<string> PosterArguments(string clip, string output, double atSeconds, int height) =>
    [
        "-y", "-nostdin", "-hide_banner", "-loglevel", "error",
        "-ss", Math.Max(0, atSeconds).ToString("0.###", CultureInfo.InvariantCulture), "-i", clip,
        "-frames:v", "1", "-vf", $"scale=-2:{height}", "-q:v", "4", "-f", "image2", "-c:v", "mjpeg", output,
    ];

    // Vídeo H.264 (perfil high, yuv420p: lo reproduce cualquier navegador y móvil), un fotograma clave cada 120 para
    // saltar fino en la línea de tiempo, audio AAC estéreo y el índice al principio (faststart) para empezar a verlo
    // sin descargarlo entero. Solo el primer vídeo y el primer audio: las pistas de datos de las cámaras no caben en MP4.
    // Con start y seconds, solo ese trozo (para la prueba): se salta hasta start sin leer lo anterior.
    internal static IReadOnlyList<string> Arguments(string source, string output, TranscodeProfile profile, double? start = null, double? seconds = null)
    {
        var args = new List<string> { "-y", "-nostdin", "-hide_banner", "-loglevel", "error", "-nostats", "-progress", "pipe:1" };
        args.AddRange(NetworkInput(source));
        if (start is { } from) args.AddRange(["-ss", from.ToString("0.###", CultureInfo.InvariantCulture)]);
        args.AddRange(["-i", source]);
        if (seconds is { } length) args.AddRange(["-t", length.ToString("0.###", CultureInfo.InvariantCulture)]);
        args.AddRange(["-map", "0:v:0", "-map", "0:a:0?", "-sn", "-dn"]);
        if (profile.MaxHeight is { } height) args.AddRange(["-vf", $"scale=-2:{height}"]);
        args.AddRange(
        [
            "-c:v", "libx264", "-preset", profile.Preset, "-crf", profile.Crf.ToString(CultureInfo.InvariantCulture),
            "-profile:v", "high", "-pix_fmt", "yuv420p", "-g", "120",
            "-c:a", "aac", "-b:a", $"{profile.AudioKbps}k", "-ac", "2",
            "-movflags", "+faststart", "-f", "mp4", output,
        ]);
        return args;
    }

    // Leyendo del almacén: se corta si deja de responder y ffmpeg vuelve a pedir desde donde iba si se cae la conexión.
    internal static IReadOnlyList<string> NetworkInput(string source) => IsLink(source)
        ? ["-rw_timeout", NetworkTimeoutMicroseconds, "-reconnect", "1", "-reconnect_on_network_error", "1", "-reconnect_delay_max", "10"]
        : [];

    private static bool IsLink(string source) =>
        source.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || source.StartsWith("http://", StringComparison.OrdinalIgnoreCase);
}
