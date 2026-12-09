using System.ComponentModel;
using Atilen.Application.Competitions;
using Atilen.Application.Matches;
using Atilen.Domain.Competitions;
using Atilen.Domain.Referees;
using Atilen.Domain.Squads;

namespace Atilen.Application.Referees;

public sealed record RefereeStatsDto(
    [property: Description("Partidos en los que figura en el equipo arbitral (de los que tiene la app).")]
    int Matches,
    [property: Description("Notas que le han puesto los equipos (sin contar los «No votado»).")]
    int Ratings,
    [property: Description("Nota media (0-10); null sin notas.")]
    double? Average,
    [property: Description("Veces que un equipo decidió no votarle («No votado»).")]
    int NoVotes,
    [property: Description("Cuántas notas de cada valor, de 0 a 10 (11 posiciones).")]
    IReadOnlyList<int> Distribution);

public sealed record RefereeCategoryDto(
    [property: Description("Clave de la categoría para filtrar los árbitros (?category=), sacada de su nombre: «3a-asturfutbol».")]
    string Key,
    [property: Description("Nombre de la categoría; sus grupos van juntos.")]
    string Name,
    CompetitionLevel Level,
    int Tier,
    [property: Description("Ámbito de la categoría (Nacional, Asturias…), para elegirla como las ligas: primero el ámbito.")]
    TerritoryDto Territory,
    [property: Description("Árbitros que han dirigido algún partido de la categoría.")]
    int Referees,
    [property: Description("Asistentes y cuartos árbitros que han estado en algún partido de la categoría.")]
    int Assistants,
    [property: Description("Partidos de la categoría con equipo arbitral.")]
    int Matches,
    [property: Description("Notas puestas en partidos de la categoría.")]
    int Ratings,
    [property: Description("Ligas (cada grupo) de la categoría, para reconocer la de un equipo por su competitionId.")]
    IReadOnlyList<Guid> CompetitionIds);

// Por qué se ordena el listado de una categoría.
public enum RefereeSort
{
    Average = 1,
    Ratings = 2,
    Matches = 3,
    Name = 4,
    LastMatch = 5,
}

public enum SortOrder
{
    Desc = 1,
    Asc = 2,
}

public sealed record RefereeCategoryListDto(
    RefereeCategoryDto Category,
    [property: Description("Función filtrada (Main o Assistant); null si van las dos.")]
    OfficialDuty? Duty,
    RefereeSort Sort,
    SortOrder Order,
    [property: Description("Árbitros de la categoría: una fila por árbitro y función, en el orden pedido.")]
    IReadOnlyList<RefereeSummaryDto> Referees);

public sealed record RefereeSummaryDto(
    Guid Id,
    string Name,
    [property: Description("Categoría de estas cifras: un árbitro sale una vez por cada categoría y función en que ha estado.")]
    string CategoryKey,
    string Category,
    [property: Description("Main: como árbitro principal; Assistant: como asistente o cuarto árbitro.")]
    OfficialDuty Duty,
    int Matches,
    int Ratings,
    double? Average,
    DateTimeOffset? LastMatchAt);

public sealed record RefereeCategoryStatsDto(string CategoryKey, string Category, OfficialDuty Duty, int Matches, int Ratings, double? Average);

public sealed record RefereeRaterDto(
    [property: Description("Nombre del club o del técnico que puso la nota, tal como era al votar.")]
    string Name,
    [property: Description("true si la puso el club; false si la puso un técnico de su cuerpo técnico.")]
    bool Club,
    [property: Description("Función del técnico en la plantilla; null si la puso el club.")]
    StaffRole? StaffRole);

public sealed record TeamRatingDto(
    [property: Description("Equipo que puso la nota.")]
    Guid TeamId,
    string TeamName,
    string? TeamCrestUrl,
    [property: Description("De 0 a 10; null si el equipo decidió no votar («No votado»).")]
    int? Score,
    [property: Description("true si el equipo decidió no votar: queda quién lo decidió, sin nota ni comentario.")]
    bool NoVote,
    [property: Description("Por qué esa nota, si lo explicó; null si no lo hizo o si la administración lo retiró.")]
    string? Comment,
    [property: Description("Comentario retirado por la administración por no respetar las normas (la nota sigue).")]
    bool CommentHidden,
    [property: Description("Jugadas del vídeo del partido que el equipo adjuntó para enseñar aciertos o errores: públicas, como la nota.")]
    IReadOnlyList<RefereeClipDto> Clips,
    RefereeRaterDto RatedBy,
    DateTimeOffset RatedAt);

public sealed record RefereeRatingDto(
    Guid MatchId,
    DateTimeOffset KickoffAt,
    string HomeTeamName,
    string AwayTeamName,
    [property: Description("Categoría del partido.")]
    string? CategoryKey,
    string? Category,
    [property: Description("Equipo que puso la nota.")]
    Guid TeamId,
    string TeamName,
    string? TeamCrestUrl,
    OfficialRole Role,
    [property: Description("De 0 a 10; null si el equipo decidió no votar.")]
    int? Score,
    bool NoVote,
    [property: Description("Null si no lo hay o si la administración lo retiró.")]
    string? Comment,
    bool CommentHidden,
    [property: Description("Jugadas adjuntas a la nota (aciertos o errores, con su recorte del vídeo).")]
    IReadOnlyList<RefereeClipDto> Clips,
    RefereeRaterDto RatedBy,
    DateTimeOffset RatedAt);

public sealed record RefereeMatchDto(
    MatchDto Match,
    string? CategoryKey,
    string? Category,
    OfficialRole Role,
    int Ratings,
    double? Average,
    [property: Description("Las notas de los dos equipos en ese partido (primero la del local), con quién las puso y por qué.")]
    IReadOnlyList<TeamRatingDto> TeamRatings);

public sealed record RefereeDetailDto(
    Guid Id,
    string Name,
    [property: Description("Su ficha en futbolasturiano.es, si la publica.")]
    string? ProfileUrl,
    RefereeStatsDto Stats,
    [property: Description("Sus cifras en cada categoría como principal y como asistente, de la categoría más alta a la más baja.")]
    IReadOnlyList<RefereeCategoryStatsDto> ByCategory,
    [property: Description("Las mejores notas con comentario o con jugadas adjuntas.")]
    IReadOnlyList<RefereeRatingDto> Best,
    [property: Description("Todas sus notas, de la más reciente a la más antigua.")]
    IReadOnlyList<RefereeRatingDto> Ratings,
    IReadOnlyList<RefereeMatchDto> Matches);

public sealed record MatchOfficialDto(
    Guid RefereeId,
    string Name,
    OfficialRole Role,
    [property: Description("Nota media que le dan los equipos en esa función (principal o asistente), en todos sus partidos.")]
    double? Average,
    int Ratings,
    [property: Description("Las notas de los dos equipos en este partido (primero la del local), con quién las puso y por qué.")]
    IReadOnlyList<TeamRatingDto> TeamRatings,
    [property: Description("La nota de tu equipo en este partido, si ya la ha puesto: es definitiva.")]
    int? MyScore,
    [property: Description("true si tu equipo decidió no votarle en este partido (también definitivo).")]
    bool MyNoVote,
    [property: Description("Jugadas que la cuenta aún puede añadir a la nota de su equipo (POST …/rating/clips): solo quien la puso, con licencia, y hasta 5 entre todas; 0 si no hay nota, es «No votado», la puso otro o ya lleva 5.")]
    int MyClipsLeft);

public sealed record MatchOfficialsDto(
    Guid MatchId,
    TeamRefDto HomeTeam,
    TeamRefDto AwayTeam,
    [property: Description("Categoría del partido, para ver sus árbitros.")]
    string? CategoryKey,
    string? Category,
    [property: Description("Jugado y con la fecha pasada: solo entonces se puntúa.")]
    bool Played,
    [property: Description("true si la cuenta puede puntuar ahora en nombre de uno de los dos equipos: su club o su cuerpo técnico vigente, con licencia.")]
    bool CanRate,
    [property: Description("true si la cuenta es de uno de los dos equipos pero no tiene licencia vigente para puntuar.")]
    bool NeedsLicense,
    Guid? RaterTeamId,
    string? RaterTeamName,
    IReadOnlyList<MatchOfficialDto> Officials);

public sealed record PendingRefereeRatingDto(
    MatchDto Match,
    Guid TeamId,
    string TeamName,
    [property: Description("Miembros del equipo arbitral del partido.")]
    int Officials,
    [property: Description("Cuántos ha contestado ya el equipo (con nota o «No votado»).")]
    int Rated,
    [property: Description("De esos, cuántos quedaron como «No votado».")]
    int NoVotes);
