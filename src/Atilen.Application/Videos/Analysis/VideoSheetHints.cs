using Atilen.Domain.OfficialSheets;

namespace Atilen.Application.Videos.Analysis;

// Lo que se sabe del acta oficial para proponer la ficha de cada jugador identificado: el lado de la plantilla y, por
// dorsal, la ficha cruzada con la línea del acta que lo lleva.
internal sealed record VideoSheetHints(MatchSide OurSide, IReadOnlyDictionary<int, Guid> SquadPlayerByShirt)
{
    public static readonly VideoSheetHints None = new(MatchSide.Home, new Dictionary<int, Guid>());

    // Con el acta cerrada, los minutos de cada dorsal de cada lado (sin los dorsales repetidos).
    public IReadOnlyDictionary<(MatchSide Side, int Shirt), int> SheetMinutes { get; init; } = new Dictionary<(MatchSide, int), int>();
}
