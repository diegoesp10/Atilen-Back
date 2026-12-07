namespace Atilen.Domain.Squads;

// De dónde salió una ficha de la plantilla: la puso el club a mano, entró con la plantilla publicada al abrirla o se
// trajo de las fichas de la federación de su comunidad.
public enum SquadPlayerSource
{
    Manual = 1,

    PublishedRoster = 2,

    Federation = 3,
}
