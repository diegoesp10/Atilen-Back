using System.Buffers;
using System.Globalization;
using System.Text.Json;
using Atilen.Application.Abstractions.Videos;

namespace Atilen.Infrastructure.Videos;

internal sealed partial class UvVideoAnalyzer
{
    private static readonly SearchValues<char> HexDigits = SearchValues.Create("0123456789abcdefABCDEF");

    private static readonly IReadOnlyDictionary<string, string> Stages = new Dictionary<string, string>
    {
        ["modelos"] = "models",
        ["equipos"] = "teams",
        ["pasada"] = "tracking",
        ["jugadas"] = "plays",
        ["revision"] = "review",
        ["salidas"] = "outputs",
    };

    // «##progreso 42» → 42; null si la línea es otra cosa.
    internal static int? ProgressPercent(string line) =>
        line.StartsWith(ProgressPrefix, StringComparison.Ordinal)
        && int.TryParse(line.AsSpan(ProgressPrefix.Length).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var percent)
            ? Math.Clamp(percent, 0, 100)
            : null;

    // «##estado {json}» → el estado detallado (con los nombres de la app); null si la línea es otra cosa o no se entiende.
    internal static VideoAnalysisLive? LiveState(string line)
    {
        if (!line.StartsWith(StatePrefix, StringComparison.Ordinal)) return null;
        try
        {
            using var document = JsonDocument.Parse(line.AsMemory(StatePrefix.Length));
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;

            var stage = root.TryGetProperty("etapa", out var s) && s.ValueKind == JsonValueKind.String && s.GetString() is { } name
                ? Stages.GetValueOrDefault(name, name)
                : "models";
            IReadOnlyList<string>? colors = root.TryGetProperty("colores", out var c) && c.ValueKind == JsonValueKind.Array
                ? c.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!).Where(IsColor).Take(2).ToList()
                : null;

            return new VideoAnalysisLive(
                stage.Length > 20 ? stage[..20] : stage,
                root.TryGetProperty("pausado", out var p) && p.ValueKind == JsonValueKind.True,
                Int(root, "t_video"), Int(root, "tramo_inicio_s"), Int(root, "tramo_fin_s"),
                Int(root, "fotogramas"), Int(root, "fotogramas_total"),
                Int(root, "jugadores_en_imagen"), Int(root, "jugadores_seguidos"),
                Pct(root, "balon_pct"), Pct(root, "calibrado_pct"),
                Dec(root, "fps"), Dec(root, "velocidad"), Int(root, "resta_s"),
                Int(root, "muestras"), Int(root, "objetivo"),
                colors is { Count: > 0 } ? colors : null,
                Int(root, "toques"), Int(root, "eventos"), Int(root, "pausa_s"));
        }
        catch (JsonException)
        {
            return null;
        }
    }

    // «##hito texto» → el texto, en una línea y sin pasarse de largo.
    internal static string? LogLine(string line)
    {
        if (!line.StartsWith(LogPrefix, StringComparison.Ordinal)) return null;
        var text = line[LogPrefix.Length..].Trim();
        return text.Length == 0 ? null : text.Length > 300 ? text[..300] : text;
    }

    // «Listo en 1.7 min: C:\Users\…\resumen.md» → «Listo en 1.7 min.»: lo que va desde la carpeta de salida no sale.
    internal static string WithoutLocalPath(string text, string folder)
    {
        var at = text.IndexOf(folder, StringComparison.OrdinalIgnoreCase);
        if (at < 0) return text;
        var kept = text[..at].TrimEnd(' ', ':', '(');
        if (kept.Length == 0) return text.Replace(folder, "…", StringComparison.OrdinalIgnoreCase);
        return kept[^1] is '.' or '!' or '?' ? kept : kept + ".";
    }

    private static bool IsColor(string value) =>
        value.Length == 7 && value[0] == '#' && value.AsSpan(1).IndexOfAnyExcept(HexDigits) < 0;

    private static int? Int(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var number)
            && double.IsFinite(number) && Math.Abs(number) < int.MaxValue
            ? (int)Math.Round(number)
            : null;

    private static decimal? Dec(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var number)
            && double.IsFinite(number) && number is >= 0 and < 1_000_000
            ? Math.Round((decimal)number, 2)
            : null;

    private static decimal? Pct(JsonElement root, string name) => Dec(root, name) is { } value ? Math.Clamp(Math.Round(value, 1), 0, 100) : null;
}
