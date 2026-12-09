using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Atilen.Application.Abstractions.Videos;

namespace Atilen.Infrastructure.Videos;

internal sealed partial class FfmpegTranscoder
{
    // Lo que imprime -progress: out_time_us (microsegundos) en las versiones nuevas, out_time_ms en las anteriores
    // (también microsegundos, pese al nombre). null si la línea no dice por dónde va.
    internal static double? ProgressSeconds(string line)
    {
        var separator = line.IndexOf('=');
        if (separator <= 0) return null;
        var key = line.AsSpan(0, separator).Trim();
        if (!key.SequenceEqual("out_time_us") && !key.SequenceEqual("out_time_ms")) return null;
        return long.TryParse(line.AsSpan(separator + 1).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var micro) && micro >= 0
            ? micro / 1_000_000d
            : null;
    }

    internal static VideoProbe ParseProbe(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;

        string? videoCodec = null, audioCodec = null;
        int width = 0, height = 0;
        double streamDuration = 0;
        if (root.TryGetProperty("streams", out var streams))
        {
            foreach (var stream in streams.EnumerateArray())
            {
                var type = Text(stream, "codec_type");
                if (type == "video" && videoCodec is null)
                {
                    videoCodec = Text(stream, "codec_name");
                    width = Number(stream, "width");
                    height = Number(stream, "height");
                    streamDuration = Decimal(stream, "duration");
                }
                else if (type == "audio" && audioCodec is null)
                {
                    audioCodec = Text(stream, "codec_name");
                }
            }
        }

        var format = root.TryGetProperty("format", out var f) ? f : default;
        var duration = format.ValueKind == JsonValueKind.Object ? Decimal(format, "duration") : 0;
        if (duration <= 0) duration = streamDuration;
        var bitrate = format.ValueKind == JsonValueKind.Object ? (long)Decimal(format, "bit_rate") : 0;
        var size = format.ValueKind == JsonValueKind.Object ? (long)Decimal(format, "size") : 0;
        if (bitrate <= 0 && duration > 0 && size > 0) bitrate = (long)(size * 8 / duration);
        var container = format.ValueKind == JsonValueKind.Object ? Text(format, "format_name") ?? "" : "";

        if (videoCodec is null || duration <= 0 || height <= 0)
            throw new VideoTranscodeException("ffprobe no reconoce el archivo como un vídeo.");

        return new VideoProbe(duration, width, height, bitrate, videoCodec, audioCodec, container);
    }

    internal static string Trim(string text)
    {
        var compact = Link().Replace(text.ReplaceLineEndings(" ").Trim(), "(enlace del almacén)");
        return compact.Length > 500 ? compact[^500..] : compact;
    }

    [GeneratedRegex(@"https?://\S+", RegexOptions.IgnoreCase)]
    private static partial Regex Link();

    private static string Describe(double seconds) => TimeSpan.FromSeconds(seconds).ToString(@"h\:mm\:ss", CultureInfo.InvariantCulture);

    private static string? Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static int Number(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number) ? number : 0;

    // ffprobe escribe los números como texto ("5781.700000").
    private static double Decimal(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out var value)) return 0;
        return value.ValueKind switch
        {
            JsonValueKind.Number => value.GetDouble(),
            JsonValueKind.String when double.TryParse(value.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed) => parsed,
            _ => 0,
        };
    }
}
