using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;

namespace Atilen.Domain.Videos;

// La salida de error del analizador en el último intento fallido (lo que escribió Python: avisos y la traza del fallo),
// para ver por qué falló sin entrar en el equipo del analizador. Va aparte del análisis porque puede ocupar cientos de KB,
// y se va con él. Llega sin las rutas de ese equipo: el trabajador las cambia antes de mandarla.
public sealed class VideoAnalysisDiagnostics
{
    public const int MaxTextLength = 256 * 1024;

    // De una salida más larga se guarda el principio (versiones y avisos al cargar) y sobre todo el final, que es donde
    // está la traza del fallo.
    private const int KeptHead = 16 * 1024;
    private const int MarkerRoom = 64;

    public Guid AnalysisId { get; private set; }
    public int Attempt { get; private set; }
    public DateTimeOffset CapturedAt { get; private set; }
    public string Text { get; private set; } = "";

    private VideoAnalysisDiagnostics() { }

    public VideoAnalysisDiagnostics(Guid analysisId, int attempt, string text, DateTimeOffset now)
    {
        AnalysisId = Guard.NotEmpty(analysisId, nameof(analysisId));
        Replace(attempt, text, now);
    }

    // La de un intento posterior sustituye a la anterior.
    public void Replace(int attempt, string text, DateTimeOffset now)
    {
        var clipped = Clip(text);
        if (clipped.Length == 0) throw new DomainException(ErrorCode.FileEmpty);
        Attempt = Math.Max(1, attempt);
        Text = clipped;
        CapturedAt = now;
    }

    // Una salida de error que cabe en MaxTextLength, sin partir ningún carácter.
    public static string Clip(string? text)
    {
        var clean = (text ?? "").TrimEnd();
        if (clean.Length <= MaxTextLength) return clean;

        var head = KeptHead;
        if (char.IsHighSurrogate(clean[head - 1])) head--;
        var tailStart = clean.Length - (MaxTextLength - KeptHead - MarkerRoom);
        if (char.IsLowSurrogate(clean[tailStart])) tailStart++;
        var marker = $"\n\n[… {(tailStart - head).ToString(System.Globalization.CultureInfo.InvariantCulture)} caracteres sin guardar …]\n\n";
        return string.Concat(clean.AsSpan(0, head), marker, clean.AsSpan(tailStart));
    }
}
