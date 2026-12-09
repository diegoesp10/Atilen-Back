namespace Atilen.Domain.Videos;

// Por qué no se pudo analizar un vídeo, para contar qué falla más (y con qué versión del analizador) sin leer cada mensaje.
// Se guarda como texto: el número de cada una no significa nada.
public enum VideoAnalysisFailureCause
{
    // Sin causa conocida: un trabajador de antes de que la contara.
    Unknown = 1,
    // El equipo del analizador no está preparado: sin uv, sin la carpeta del analizador o sin el archivo del vídeo.
    Setup = 2,
    // Torch no ve ninguna GPU en el equipo del analizador.
    NoGpu = 3,
    // No se pudo bajar el vídeo del servidor (el enlace caducó o el archivo no está).
    Download = 4,
    // El analizador terminó con un error (su traza, en la salida de error).
    Crashed = 5,
    // Dejó de dar señales y se paró.
    Hung = 6,
    // Superó el tiempo máximo del análisis.
    TimedOut = 7,
    // El archivo del vídeo está dañado o cortado: se leyeron muy pocos fotogramas.
    DamagedVideo = 8,
    // Terminó sin dejar la propuesta, o la dejó en un formato o una versión que esta app no lee.
    BadOutput = 9,
    // El servidor no aceptó el resultado (no cabe o no se puede leer).
    ResultRejected = 10,
    // La red o el disco del trabajador: pasajero, vuelve a la cola mientras queden intentos.
    Transient = 11,
    // El trabajador dejó de dar señales a medias (se cerró, se colgó el equipo).
    WorkerLost = 12,
    // El vídeo se eliminó antes de empezar.
    VideoDeleted = 13,
}
