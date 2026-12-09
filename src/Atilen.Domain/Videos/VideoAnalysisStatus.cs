namespace Atilen.Domain.Videos;

// En cola, analizándose, con la propuesta lista, fallido (sin GPU, sin analizador, vídeo ilegible...), cancelado o en
// pausa por el cuerpo técnico. El análisis nunca toca el vídeo ni el acta: solo deja una propuesta que el cuerpo técnico
// revisa y vuelca.
public enum VideoAnalysisStatus
{
    Pending = 1,
    Running = 2,
    Ready = 3,
    Failed = 4,
    Cancelled = 5,
    // Parado por el cuerpo técnico. Si estaba analizándose, el analizador lo sigue teniendo (con su latido) y el proceso
    // espera sin perder lo hecho; si estaba en cola, no se empieza hasta que se reanude.
    Paused = 6,
}
