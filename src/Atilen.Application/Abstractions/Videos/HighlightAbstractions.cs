namespace Atilen.Application.Abstractions.Videos;

// Jugadas destacadas: cuántas guarda cada cuenta y cómo se recortan (en el servicio de vídeo, aparte de la compresión para
// que una jugada de 20 segundos no espere detrás de un partido entero comprimiéndose).
public sealed class HighlightOptions
{
    public const string SectionName = "Highlights";

    public int MaxPerAccount { get; set; } = 200;

    public int MaxAttempts { get; set; } = 3;

    public int PollSeconds { get; set; } = 30;

    // Se recodifica para cortar en el fotograma exacto (copiando el vídeo, el corte caería en el fotograma clave anterior):
    // una jugada de 20 s a 1080p son unos segundos de CPU.
    public int Crf { get; set; } = 20;

    public string Preset { get; set; } = "veryfast";

    public int MaxHeight { get; set; } = 1080;

    public int AudioKbps { get; set; } = 128;

    public int PosterHeight { get; set; } = 360;

    // Horas que se deja un recorte que ya no tiene ninguna cuenta antes de borrar su archivo (por si alguien lo está
    // guardando justo entonces).
    public int UnusedHours { get; set; } = 24;
}

public sealed record ClipResult(long SizeBytes, double DurationSeconds, int Height);

// Recorta un tramo de un vídeo (ruta del disco o enlace firmado del almacén: con -ss antes de la entrada ffmpeg pide solo
// ese trozo, sin bajar el partido) y saca su portada.
public interface IVideoClipper
{
    bool IsAvailable { get; }

    Task<ClipResult> CutAsync(string source, string output, double startSeconds, double seconds, TranscodeProfile profile, CancellationToken cancellationToken);

    // Un JPEG del fotograma de atSeconds del recorte, de height píxeles de alto; workFile se borra al acabar.
    Task<byte[]> PosterAsync(string clip, string workFile, double atSeconds, int height, CancellationToken cancellationToken);
}

// Enlace entre quien guarda jugadas y el proceso que las recorta (los dos viven en el servicio de vídeo).
public interface IHighlightRenderSignal
{
    void Wake();

    Task WaitAsync(TimeSpan timeout, CancellationToken cancellationToken);
}
