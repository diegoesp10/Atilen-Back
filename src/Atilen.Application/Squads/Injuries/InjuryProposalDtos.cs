using System.ComponentModel;
using Atilen.Domain.Squads;

namespace Atilen.Application.Squads.Injuries;

public sealed record InjuryProposalDto(
    Guid Id,
    Guid SquadPlayerId,
    string PlayerName,
    Guid MatchId,
    int Matchday,
    // No MatchDay: el JSON no distingue mayúsculas y chocaría con Matchday (la jornada).
    [property: Description("Día del partido (hora de España): el parte se propone con este día.")]
    DateOnly MatchDate,
    string HomeTeam,
    string AwayTeam,
    [property: Description("Minuto en que dejó el campo según el acta oficial; null si acabó el partido.")]
    int? Minute,
    [property: Description("La frase de la crónica que lo cuenta.")]
    string Excerpt,
    [property: Description("Lo que le pasó, como lo dice la crónica (\"luxación en su codo izquierdo\").")]
    string Phrase,
    string SourceUrl,
    [property: Description("Tipo de lesión que encaja con lo que dice la crónica (código del catálogo); null si ninguno.")]
    string? SuggestedType,
    [property: Description("Sitio del cuerpo que nombra la frase de la crónica (código del catálogo), entre los que pregunta el tipo sugerido; con sitio fijo, ese si no precisa más; null si no lo dice.")]
    string? SuggestedSite,
    [property: Description("Lado que dice la frase de la crónica (Left o Right), si el sitio tiene dos; null si no lo dice.")]
    BodySide? SuggestedSide,
    DateTimeOffset DetectedAt);

public sealed record MatchInjuryDto(
    Guid SquadPlayerId,
    string PlayerName,
    int? Minute,
    string Phrase,
    [property: Description("true: ya registrada como lesión; false: posible lesión sin confirmar (solo la ve el cuerpo técnico).")]
    bool Confirmed,
    Guid? InjuryId,
    Guid? ProposalId,
    string? TypeLabel,
    [property: Description("Su línea en el acta oficial, para marcarlo también en la alineación; null si no se encuentra.")]
    Guid? SheetLineId = null,
    [property: Description("Dónde fue la lesión registrada (\"Rodilla izquierda\", \"Ligamento cruzado anterior (LCA), rodilla derecha\"); null si no lo dice o es una posible lesión.")]
    string? Location = null);
