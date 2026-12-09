namespace Atilen.Domain.OfficialSheets;

// Una persona del cuerpo técnico en el acta: la función tal como la escribe la federación («2ºEntrenador», «DEL. Campo»)
// y el nombre en «APELLIDOS, NOMBRE». Sus tarjetas van en la misma lista que las de los jugadores: dos amarillas son
// expulsión, como a ellos.
public sealed record OfficialStaffData(MatchSide Side, string Role, string FullName, int YellowCards = 0, bool RedCard = false);
