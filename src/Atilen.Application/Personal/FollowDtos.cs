using System.ComponentModel;
using Atilen.Application.Matches;
using Atilen.Application.Teams.Roster;
using Atilen.Domain.Follows;
using Atilen.Domain.Matches;
using Atilen.Domain.Players;

namespace Atilen.Application.Personal;

// El seguimiento («ojeo») de equipos y jugadores de las cuentas de jugador y de entrenador: lo público de cada uno
// (próximo partido, último resultado, clasificación y números de las actas oficiales) y una nota que solo ve quien
// sigue. Lo que enseña es lo mismo que la ficha pública del equipo: nada interno de ningún club.

public sealed record FollowDto(
    Guid Id,
    FollowKind Kind,
    [property: Description("Nota privada: solo la ve quien sigue.")]
    string? Note,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    [property: Description("El equipo seguido (o el del jugador seguido) en la temporada que se está viendo.")]
    FollowedTeamDto Team,
    [property: Description("Solo al seguir a un jugador: su ficha con los números de su temporada según las actas oficiales; null si su club lo ha retirado de la plantilla publicada (Withdrawn).")]
    FollowedPlayerDto? Player = null,
    [property: Description("Se seguía a un jugador que su club ha retirado de la plantilla publicada: ya no se enseña nada de él.")]
    bool Withdrawn = false);

public sealed record FollowedTeamDto(
    Guid Id,
    string Name,
    string ShortName,
    string? CrestUrl,
    [property: Description("Liga de la temporada que se está viendo; null si el equipo no juega ninguna en ella.")]
    string? CompetitionName,
    string? SeasonLabel,
    [property: Description("Puesto en la clasificación oficial; null si aún no la hay.")]
    int? Position,
    int? Played,
    int? Points,
    [property: Description("El que se está jugando o, si no, el próximo programado; null si no queda ninguno.")]
    FollowedMatchDto? NextMatch,
    [property: Description("El último con resultado; null si aún no ha jugado ninguno.")]
    FollowedMatchDto? LastMatch);

public sealed record FollowedMatchDto(
    Guid MatchId,
    int Matchday,
    DateTimeOffset KickoffAt,
    MatchStatus Status,
    [property: Description("El equipo seguido juega en casa.")]
    bool Home,
    TeamRefDto Opponent,
    int? GoalsFor,
    int? GoalsAgainst,
    [property: Description("Resultado para el equipo seguido: W, D o L; null sin resultado.")]
    string? Outcome);

public sealed record FollowedPlayerDto(
    Guid RosterEntryId,
    string FullName,
    Position? Position,
    [property: Description("Temporada de la ficha seguida, que es la de sus números.")]
    string? SeasonLabel,
    [property: Description("Totales de esa temporada según las actas oficiales; null si aún no aparece en ninguna.")]
    RosterEntryStatsDto? Stats,
    [property: Description("Dorsales que ha llevado según las actas oficiales, del más usado al menos. La ficha no tiene dorsal fijo.")]
    IReadOnlyList<ShirtNumberUsageDto> ShirtNumbers);

public sealed record FollowRefDto(Guid Id, FollowKind Kind, Guid TeamId, Guid? RosterEntryId);

public sealed record FollowTargetsDto(
    [property: Description("La cuenta puede seguir: es de jugador o de entrenador y tiene licencia (la de su club o la individual).")]
    bool CanFollow,
    [property: Description("Cuántos equipos y jugadores se pueden seguir a la vez.")]
    int Max,
    IReadOnlyList<FollowRefDto> Follows);
