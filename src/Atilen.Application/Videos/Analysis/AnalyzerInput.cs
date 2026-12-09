using System.Globalization;
using System.Text.Json;
using Atilen.Application.Abstractions.Videos;
using FluentValidation;
using FluentValidation.Results;

namespace Atilen.Application.Videos.Analysis;

// Lo que manda el trabajador de análisis, comprobado y recortado antes de guardarlo: la propuesta, los modelos, los
// recortes y la carpeta de salida.
internal static class AnalyzerInput
{
    // La propuesta tal como la deja el analizador, compacta y de una versión que esta app entiende.
    public static string ValidProposal(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) throw Invalid(nameof(AnalyzerResult.ProposalJson), "Falta la propuesta del análisis.");
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            var version = root.ValueKind == JsonValueKind.Object && root.TryGetProperty("version", out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var number)
                ? number
                : (int?)null;
            if (version is not { } known || !AnalyzerProtocol.ProposalVersions.Contains(known))
                throw Invalid(nameof(AnalyzerResult.ProposalJson),
                    $"La propuesta es de la versión {version?.ToString(CultureInfo.InvariantCulture) ?? "desconocida"} y esta app solo entiende la "
                    + $"{string.Join(", ", AnalyzerProtocol.ProposalVersions.Order())}: actualiza la app o el analizador para que vayan a la par.");
            return JsonSerializer.Serialize(root);
        }
        catch (JsonException)
        {
            throw Invalid(nameof(AnalyzerResult.ProposalJson), "La propuesta no es un JSON que se pueda leer.");
        }
    }

    public static IReadOnlyList<VideoAnalysisModel> ValidModels(IReadOnlyList<VideoAnalysisModel>? models)
    {
        var list = models ?? [];
        if (list.Count > VideoAnalysisModel.MaxModels)
            throw Invalid(nameof(AnalyzerResult.Models), $"Como mucho {VideoAnalysisModel.MaxModels} modelos.");
        return list
            .Select(m => new VideoAnalysisModel(Clean(m.Role) ?? "modelo", Clean(m.Model) ?? "desconocido", Clean(m.Training), Clean(m.Engine), Clean(m.Fingerprint)))
            .ToList();

        static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : Truncate(text.Trim(), VideoAnalysisModel.MaxTextLength);
    }

    public static IReadOnlyList<AnalyzerCrop> ValidCrops(IReadOnlyList<AnalyzerCrop>? crops)
    {
        var list = crops ?? [];
        if (list.Count > AnalyzerProtocol.MaxCrops)
            throw Invalid(nameof(AnalyzerResult.Crops), $"Como mucho {AnalyzerProtocol.MaxCrops} recortes.");
        if (list.Any(c => c.Tracklet < 0 || c.Content is not { Length: > 0 and <= AnalyzerProtocol.MaxCropBytes }))
            throw Invalid(nameof(AnalyzerResult.Crops), $"Cada recorte tiene que traer su jugador y su imagen (hasta {AnalyzerProtocol.MaxCropBytes / 1024} KB).");
        if (list.Sum(c => (long)c.Content.Length) > AnalyzerProtocol.MaxCropsTotalBytes)
            throw Invalid(nameof(AnalyzerResult.Crops), $"Los recortes juntos no pueden pasar de {AnalyzerProtocol.MaxCropsTotalBytes / (1024 * 1024)} MB.");
        return list.GroupBy(c => c.Tracklet).Select(g => g.First()).ToList();
    }

    // La carpeta de salida queda apuntada tal como la nombra el trabajador (relativa a la suya); si no dice nada razonable,
    // la de siempre.
    public static string OutputPath(string? path, Guid videoId) =>
        path is { Length: > 0 and <= 200 } && path.All(c => !char.IsControl(c)) ? path.Trim() : $"analysis/{videoId:N}";

    public static ValidationException Invalid(string field, string message) => new([new ValidationFailure(field, message)]);

    public static string Truncate(string text, int length) => text.Length > length ? text[..length] : text;
}
