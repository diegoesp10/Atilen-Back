namespace Atilen.Domain.Privacy;

// Los plazos de conservación de la política de privacidad (apartado 11) que se cumplen solos, en el trabajo de los plazos.
// En días, con los bisiestos que caben, para no quedarse cortos.
public static class RetentionPeriods
{
    // Registro de actividad: 2 años desde cada acción.
    public static readonly TimeSpan ActivityLog = TimeSpan.FromDays(731);

    // Lo que acredita una baja: 5 años, el plazo de prescripción de las acciones legales.
    public static readonly TimeSpan DeletionProof = TimeSpan.FromDays(1827);

    // Un club que se da de baja se guarda cerrado 1 año, por si vuelve: después se borran sus plantillas con lo suyo, su
    // taquilla y sus nombramientos.
    public static readonly TimeSpan ClosedClub = TimeSpan.FromDays(366);

    // Compras, licencias, cobros y movimientos del saldo: 6 años, el de la normativa mercantil (cubre el de la fiscal).
    public static readonly TimeSpan Payments = TimeSpan.FromDays(2192);

    // Elecciones de cookies: cada una vale un año y se guarda otro más para poder demostrarla.
    public static readonly TimeSpan CookieConsents = TimeSpan.FromDays(731);

    // Solicitudes de piloto: un año desde su último cambio (de un club que no llega a darse de alta no hace falta más).
    public static readonly TimeSpan PilotRequests = TimeSpan.FromDays(366);
}
