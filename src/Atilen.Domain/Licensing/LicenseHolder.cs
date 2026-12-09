namespace Atilen.Domain.Licensing;

// De quién es la licencia: de un club (cubre sus equipos, con su cuerpo técnico y sus jugadores) o de una persona, el
// jugador o el entrenador que la paga para sus propias herramientas aunque no esté en ningún club.
public enum LicenseHolder
{
    Club = 1,
    Player = 2,
    Coach = 3,
}
