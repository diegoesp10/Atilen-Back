using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Atilen.Application.Abstractions.Videos;
using Atilen.Application.Videos.Analysis;
using Atilen.Domain.Videos;

namespace Atilen.Infrastructure.Videos;

internal sealed partial class UvVideoAnalyzer
{
    // Los análisis de antes de que el analizador tuviera nombre: era el mismo, en su versión 0.x.
    private const string UnnamedAnalyzer = "Ojeador";

    private const int MaxCropBytes = 512 * 1024;

    // El nombre y la versión que el analizador escribe en analisis.json salen de NOMBRE y __version__ de su paquete
    // (tt_analisis/__init__.py). Sin versión no se sabe cuál es.
    internal static VideoAnalyzerIdentity? IdentityFrom(string source)
    {
        var version = Assignment(source, "__version__");
        if (version is null) return null;
        var name = Assignment(source, "NOMBRE") ?? UnnamedAnalyzer;
        return new VideoAnalyzerIdentity(name.Length > 40 ? name[..40] : name, version.Length > 40 ? version[..40] : version);

        static string? Assignment(string source, string variable) =>
            Regex.Match(source, $"""^{Regex.Escape(variable)}\s*=\s*["']([^"'\r\n]+)["']""", RegexOptions.Multiline) is { Success: true } match
                ? match.Groups[1].Value.Trim()
                : null;
    }

    // Lo que deja el analizador en su carpeta: la propuesta (acta-propuesta.json, que se guarda compacta), quién analizó,
    // la calidad y los modelos (analisis.json) y el recorte de cada jugador de la propuesta.
    internal static VideoAnalysisRun ReadRun(string folder, string outputKey)
    {
        var proposalFile = Path.Combine(folder, "acta-propuesta.json");
        var analysisFile = Path.Combine(folder, "analisis.json");
        if (!File.Exists(proposalFile) || !File.Exists(analysisFile))
            throw new VideoAnalysisException(VideoAnalysisFailureCause.BadOutput, "El analizador terminó sin dejar la propuesta (acta-propuesta.json y analisis.json).");

        string proposalJson;
        using (var proposalDocument = ParseJson(proposalFile))
        {
            EnsureKnownVersion(proposalDocument.RootElement);
            proposalJson = JsonSerializer.Serialize(proposalDocument.RootElement);
        }

        using var document = ParseJson(analysisFile);
        var root = document.RootElement;

        var count = Object(root, "recuento");
        var videoInfo = Object(root, "video");
        var parameters = Object(root, "parametros");

        // Quién analizó: el nombre y la versión del analizador y cada modelo con su entrenamiento, motor y huella. Los
        // análisis de antes de que el analizador tuviera nombre solo traen la versión y las rutas de los pesos.
        var analyzer = Object(root, "analizador");
        var name = Text(analyzer, "nombre") ?? UnnamedAnalyzer;
        var version = Text(analyzer, "version") ?? Text(root, "version") ?? "desconocida";
        IReadOnlyList<VideoAnalysisModel> models = analyzer is { } a && a.TryGetProperty("modelos", out var described) && described.ValueKind == JsonValueKind.Array
            ? described.EnumerateArray().Where(m => m.ValueKind == JsonValueKind.Object).Select(ReadModel).Take(VideoAnalysisModel.MaxModels).ToList()
            : parameters is { } p && p.TryGetProperty("modelos", out var paths) && paths.ValueKind == JsonValueKind.Object
                ? paths.EnumerateObject().Select(m => new VideoAnalysisModel(m.Name, m.Value.ToString())).Take(VideoAnalysisModel.MaxModels).ToList()
                : [];

        decimal? pitchLength = null, pitchWidth = null;
        if (parameters is { } pp && pp.TryGetProperty("campo_m", out var pitch) && pitch.ValueKind == JsonValueKind.Array && pitch.GetArrayLength() == 2)
        {
            pitchLength = Math.Round(pitch[0].GetDecimal(), 1);
            pitchWidth = Math.Round(pitch[1].GetDecimal(), 1);
        }

        var seconds = (int)Math.Round(Math.Max(0, Number(videoInfo, "tramo_fin_s") - Number(videoInfo, "tramo_inicio_s")));

        // Lo que se pudo leer del archivo (análisis anteriores no lo traen: null). Muy poco es un vídeo dañado.
        decimal? read = count is { } c && c.TryGetProperty("pct_leido", out var readValue) && readValue.ValueKind == JsonValueKind.Number
            ? Percent(readValue.GetDouble())
            : null;
        if (read < MinReadFramesPct)
            throw new VideoAnalysisException(VideoAnalysisFailureCause.DamagedVideo, string.Create(CultureInfo.GetCultureInfo("es-ES"),
                $"El analizador solo pudo leer el {read:0.#} % de los fotogramas del vídeo: el archivo parece dañado o cortado. Vuelve a subirlo."));

        var crops = new Dictionary<int, byte[]>();
        var root2 = Path.GetFullPath(folder);
        foreach (var player in VideoProposal.Parse(proposalJson).Players)
        {
            if (player.CropFile is null) continue;
            var path = Path.GetFullPath(Path.Combine(root2, player.CropFile));
            if (!path.StartsWith(root2, StringComparison.OrdinalIgnoreCase) || !File.Exists(path)) continue;
            var info = new FileInfo(path);
            if (info.Length is > 0 and <= MaxCropBytes) crops[player.Tracklet] = File.ReadAllBytes(path);
        }

        return new VideoAnalysisRun(
            outputKey,
            name.Length > 40 ? name[..40] : name,
            version.Length > 40 ? version[..40] : version,
            models,
            proposalJson,
            (int)Number(count, "fotogramas"),
            Percent(Number(count, "pct_con_balon")),
            Percent(Number(count, "pct_calibrados")),
            seconds,
            pitchLength,
            pitchWidth,
            crops,
            read);
    }

    // Un JSON que no se puede leer (o con NaN, que no es JSON) es un fallo del análisis, no algo pasajero.
    private static JsonDocument ParseJson(string file)
    {
        try
        {
            return JsonDocument.Parse(File.ReadAllText(file, Encoding.UTF8));
        }
        catch (JsonException ex)
        {
            throw new VideoAnalysisException(VideoAnalysisFailureCause.BadOutput, $"El analizador dejó {Path.GetFileName(file)} en un formato que no se puede leer: {ex.Message}");
        }
    }

    private static void EnsureKnownVersion(JsonElement proposal)
    {
        var version = proposal.TryGetProperty("version", out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var number) ? number : (int?)null;
        if (version is { } known && AnalyzerProtocol.ProposalVersions.Contains(known)) return;
        throw new VideoAnalysisException(VideoAnalysisFailureCause.BadOutput,
            $"El analizador dejó una propuesta de la versión {version?.ToString(CultureInfo.InvariantCulture) ?? "desconocida"} y esta app solo entiende la "
            + $"{string.Join(", ", AnalyzerProtocol.ProposalVersions.Order())}: actualiza la app o el analizador para que vayan a la par.");
    }

    private static JsonElement? Object(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Object ? value : null;

    private static string? Text(JsonElement? element, string name) =>
        element is { ValueKind: JsonValueKind.Object } e && e.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
        && value.GetString() is { Length: > 0 } text
            ? text.Trim()
            : null;

    // {"que": "balon", "modelo": "RF-DETR Medium", "entrenamiento": "rfdetr-balon-20261117-v2", "motor": "PyTorch", "huella": "7ac16f16"}.
    private static VideoAnalysisModel ReadModel(JsonElement model) => new(
        Text(model, "que") ?? "modelo",
        Text(model, "modelo") ?? "desconocido",
        Text(model, "entrenamiento"),
        Text(model, "motor"),
        Text(model, "huella"));

    private static double Number(JsonElement? element, string name) =>
        element is { } e && e.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number ? value.GetDouble() : 0;

    private static decimal Percent(double value) => Math.Round((decimal)Math.Clamp(value, 0, 100), 1);
}
