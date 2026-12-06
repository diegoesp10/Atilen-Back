using System.ComponentModel;
using Atilen.Domain.Highlights;
using Atilen.Domain.Players;

namespace Atilen.Application.Highlights;

public sealed record HighlightPlayerDto(Guid SquadPlayerId, string Name);

public sealed record HighlightDto(
    Guid Id,
    string Title,
    [property: Description("Goal, Shot, Save, Recovery, Pass, Dribble, Defense u Other.")]
    HighlightKind Kind,
    [property: Description("Manual (cortada viendo el vídeo), Ojeador (guardada desde una acción del análisis) o Sent (la mandó el cuerpo técnico).")]
    HighlightOrigin Origin,
    [property: Description("Quién la mandó, en las de origen Sent.")]
    string? SentBy,
    Guid VideoId,
    Guid MatchId,
    Guid SquadId,
    Guid TeamId,
    string TeamName,
    [property: Description("«Local vs Visitante» del partido del que sale.")]
    string MatchTitle,
    DateTimeOffset? KickoffAt,
    [property: Description("Segundo del vídeo del partido en el que empieza, a la décima.")]
    decimal StartSeconds,
    decimal EndSeconds,
    decimal DurationSeconds,
    [property: Description("Pending (en cola para prepararse), Rendering, Ready (se puede ver) o Failed.")]
    HighlightClipStatus Status,
    [property: Description("Alto del recorte en píxeles, cuando está listo.")]
    int? Height,
    [property: Description("Tiene portada: GET /media/highlights/{id}/poster.")]
    bool HasPoster,
    [property: Description("Protagonistas: fichas de la plantilla del vídeo.")]
    IReadOnlyList<HighlightPlayerDto> Players,
    [property: Description("La puede mandar a los jugadores de la plantilla (POST /media/highlights/{id}/send): el técnico, mientras siga en su cuerpo técnico.")]
    bool CanSend,
    [property: Description("Puede cambiar los protagonistas: solo el técnico (en las del jugador, el protagonista es él).")]
    bool CanEditPlayers,
    [property: Description("Club que la cubre: cuenta en su espacio y, en las de un jugador, en las que el club le cubre. null si la cubre la licencia del jugador o, después de dejar el club, ninguno.")]
    string? CoveredBy,
    DateTimeOffset CreatedAt);

public sealed record HighlightTicketDto(Guid HighlightId, string Ticket, DateTimeOffset ExpiresAt);

public sealed record HighlightPosterDto(byte[] Content);

public sealed record HighlightRecipientDto(
    Guid SquadPlayerId,
    string Name,
    Position? Position,
    [property: Description("Tiene cuenta en la app (ficha vinculada): solo a esos se les puede mandar.")]
    bool HasAccount,
    [property: Description("Ya tiene esta jugada en «Mis jugadas».")]
    bool AlreadyHas,
    [property: Description("Es protagonista de la jugada.")]
    bool Protagonist,
    [property: Description("Le queda sitio: su club le cubre alguna más o tiene su licencia (sin llegar al máximo por cuenta).")]
    bool HasRoom = true);

public sealed record HighlightRecipientsDto(Guid HighlightId, IReadOnlyList<HighlightRecipientDto> Players);

public sealed record HighlightSendResultDto(
    [property: Description("Jugadores a los que les ha llegado.")]
    IReadOnlyList<string> Sent,
    [property: Description("Jugadores elegidos a los que no les llega: sin cuenta, ya la tenían o no les queda sitio.")]
    IReadOnlyList<string> Skipped);
