namespace Atilen.Domain.Videos;

// Tal cual se subió (en cola para comprimir), comprimiéndose, listo (comprimido o ya ligero) o con la compresión
// fallida. En todos los estados el vídeo se ve y se descarga: hasta que está listo se sirve el original.
public enum VideoStatus
{
    Uploaded = 1,
    Processing = 2,
    Ready = 3,
    Failed = 4,
}
