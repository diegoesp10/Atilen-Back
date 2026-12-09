using System.ComponentModel;
using Atilen.Application.Referees;
using Atilen.Domain.Highlights;
using Atilen.Domain.Moderation;
using Atilen.Domain.Referees;

namespace Atilen.Application.Moderation;

public sealed record CommentCheckDto(
    [property: Description("true si el texto se puede publicar.")]
    bool Allowed,
    [property: Description("Palabras o expresiones prohibidas que aparecen (como están en la lista).")]
    IReadOnlyList<string> Terms,
    [property: Description("El motivo, si no se puede publicar.")]
    string? Message);

// --- Administración: comentarios de las notas a los árbitros ---

public enum CommentFilter
{
    All = 1,
    Flagged = 2,
    Hidden = 3,
    Visible = 4,
}

public sealed record RefereeCommentAdminDto(
    Guid RatingId,
    Guid RefereeId,
    string RefereeName,
    Guid MatchId,
    DateTimeOffset KickoffAt,
    string HomeTeamName,
    string AwayTeamName,
    [property: Description("Equipo que puso la nota.")]
    string TeamName,
    RefereeRaterDto RatedBy,
    OfficialRole Role,
    int? Score,
    [property: Description("El comentario completo, también si está oculto.")]
    string Comment,
    [property: Description("Retirado por la administración: la nota se publica, el comentario no.")]
    bool Hidden,
    DateTimeOffset? HiddenAt,
    [property: Description("Palabras o expresiones de la lista actual que contiene (puede ser anterior a ellas).")]
    IReadOnlyList<string> FlaggedTerms,
    DateTimeOffset RatedAt);

public sealed record RefereeCommentsDto(
    int Total,
    int Flagged,
    int Hidden,
    [property: Description("Los comentarios del filtro, del más reciente al más antiguo.")]
    IReadOnlyList<RefereeCommentAdminDto> Comments);

// --- Administración: jugadas adjuntas a las notas a los árbitros ---

public sealed record RefereeClipAdminDto(
    [property: Description("Id de la jugada adjunta (el de GET /media/referee-clips/{id}/stream).")]
    Guid ClipId,
    Guid RatingId,
    Guid RefereeId,
    string RefereeName,
    Guid MatchId,
    DateTimeOffset KickoffAt,
    string HomeTeamName,
    string AwayTeamName,
    [property: Description("Equipo que puso la nota y adjuntó la jugada.")]
    string TeamName,
    RefereeRaterDto RatedBy,
    OfficialRole Role,
    int? Score,
    RefereeCallVerdict Verdict,
    RefereeCallKind Call,
    int? Minute,
    [property: Description("La explicación completa, también si la jugada está retirada.")]
    string? Note,
    decimal DurationSeconds,
    HighlightClipStatus Status,
    [property: Description("Retirada por la administración: la nota sigue, la jugada no se enseña (tampoco aquí se puede ver).")]
    bool Hidden,
    DateTimeOffset? HiddenAt,
    [property: Description("Palabras o expresiones de la lista actual que contiene la explicación.")]
    IReadOnlyList<string> FlaggedTerms,
    DateTimeOffset RatedAt);

public sealed record RefereeClipsAdminDto(
    int Total,
    int Flagged,
    int Hidden,
    [property: Description("Las jugadas del filtro, de la nota más reciente a la más antigua.")]
    IReadOnlyList<RefereeClipAdminDto> Clips);

// --- Administración: la tabla PalabrasProhibidas ---

public sealed record ForbiddenWordDto(
    [property: Description("Como se compara: minúsculas, sin tildes salvo la ñ.")]
    string Term,
    ForbiddenWordKind Kind,
    DateTimeOffset CreatedAt);

public sealed record ForbiddenWordsDto(int Total, IReadOnlyList<ForbiddenWordDto> Words);
