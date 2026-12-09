namespace Atilen.Domain.Licensing;

// Lo que se cobra en una suscripción: la licencia de club y, aparte, cada licencia de técnico, cada equipo y cada ampliación
// del espacio de vídeo; o la licencia individual de un jugador o de un entrenador sin club (los precios están en la
// configuración).
public enum LicenseItem
{
    Club = 1,
    StaffSeat = 2,
    IndividualPlayer = 3,
    IndividualCoach = 4,
    StoragePack = 5,
    Team = 6,
}
