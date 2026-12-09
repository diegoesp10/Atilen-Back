namespace Atilen.Domain.Reschedules;

public enum RescheduleStatus
{
    // Abierta: los dos equipos se mandan propuestas y mensajes hasta que uno acepta la última del otro.
    Negotiating = 1,

    // Los dos están de acuerdo con la fecha y hora nuevas; falta que la federación lo cambie en el calendario.
    Agreed = 2,

    // La federación ya ha puesto el partido a la fecha y hora acordadas (lo dice el calendario de la liga).
    Applied = 3,

    // El equipo al que se le pidió el cambio lo ha rechazado.
    Declined = 4,

    // El equipo que lo pidió lo ha retirado antes de llegar a un acuerdo.
    Withdrawn = 5,

    // Uno de los dos ha anulado el acuerdo antes de que la federación lo aplicara (no lo admite, se lo han pensado...).
    Cancelled = 6,

    // El partido empezó, se jugó o se canceló sin que el cambio llegara a aplicarse.
    Expired = 7,
}
