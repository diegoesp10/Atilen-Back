using System.ComponentModel;
using Atilen.Domain.Highlights;
using Atilen.Domain.Videos;

namespace Atilen.Application.Videos;

public sealed record TeamStorageDto(
    Guid TeamId,
    string TeamName,
    string? TeamCrestUrl,
    [property: Description("Ampliaciones de este equipo (valen con la licencia contratada).")]
    int Packs,
    [property: Description("Espacio que vale ahora, en bytes: lo que incluye cada equipo más sus ampliaciones (en la prueba, lo incluido).")]
    long LimitBytes,
    [property: Description("Lo que ocupan sus vídeos (todas las temporadas), las jugadas destacadas recortadas de ellos que cubre el club y sus subidas en curso, en bytes.")]
    long UsedBytes,
    [property: Description("Lo que le queda libre, en bytes (0 si ya está lleno).")]
    long FreeBytes,
    [property: Description("true si ya no le cabe nada: hasta liberar espacio o ampliarlo, su cuerpo técnico no puede subir más vídeos.")]
    bool Full);

public sealed record ClubStorageDto(
    [property: Description("GB que incluye cada equipo, también durante la prueba. Los GB son decimales (1 GB = 1.000.000.000 bytes), como los factura Cloudflare R2.")]
    int IncludedGb,
    [property: Description("GB de cada ampliación.")]
    int PackGb,
    [property: Description("Ampliaciones que paga la licencia en el periodo en curso (las de todos los equipos).")]
    int Packs,
    [property: Description("Ampliaciones que se pagarán desde la próxima renovación si se han quitado.")]
    int? NextPacks,
    [property: Description("Espacio de todos los equipos, en bytes.")]
    long LimitBytes,
    [property: Description("Lo que ocupan los vídeos de todos los equipos, sus jugadas destacadas que cubre el club y sus subidas en curso, en bytes.")]
    long UsedBytes,
    [property: Description("Lo que queda libre entre todos, en bytes.")]
    long FreeBytes,
    [property: Description("true si algún equipo ya no tiene sitio.")]
    bool Full,
    [property: Description("El espacio de cada equipo, en el orden en que se vincularon al club: cada uno tiene el suyo.")]
    IReadOnlyList<TeamStorageDto> Teams);

public sealed record ClubStorageTeamDto(
    Guid TeamId,
    string TeamName,
    string? TeamCrestUrl,
    int Videos,
    [property: Description("Lo que ocupan los vídeos del equipo, en bytes.")]
    long SizeBytes,
    [property: Description("Lo que tienen reservado sus subidas en curso, en bytes.")]
    long UploadingBytes,
    [property: Description("Lo que ocupan las jugadas destacadas recortadas de sus vídeos que cubre el club, en bytes.")]
    long HighlightBytes = 0,
    [property: Description("Cuántos recortes de jugadas cuentan en su espacio (cada uno una vez, aunque lo tengan varias cuentas).")]
    int Highlights = 0);

public sealed record ClubStorageVideoDto(
    Guid VideoId,
    Guid MatchId,
    Guid SquadId,
    Guid TeamId,
    string TeamName,
    [property: Description("«Local vs Visitante dd-mm-aaaa».")]
    string Title,
    VideoPart Part,
    VideoStatus Status,
    [property: Description("Lo que ocupa ahora en el almacén (comprimido, si ya se ha comprimido), en bytes.")]
    long SizeBytes,
    [property: Description("Lo que ocupaba al subirlo, si se ha comprimido.")]
    long? OriginalSizeBytes,
    DateTimeOffset? KickoffAt,
    DateTimeOffset UploadedAt,
    string UploadedBy);

public sealed record ClubStorageClipDto(
    Guid ClipId,
    Guid TeamId,
    string TeamName,
    Guid VideoId,
    Guid MatchId,
    Guid SquadId,
    [property: Description("El nombre que le puso quien la guardó: el del cuerpo técnico si la tiene, si no el del primer jugador. null si solo va adjunta a notas a árbitros.")]
    string? Title,
    [property: Description("Su tipo, con el mismo criterio que Title; null si solo va adjunta a notas a árbitros.")]
    HighlightKind? Kind,
    [property: Description("«Local vs Visitante» del partido del que sale.")]
    string MatchTitle,
    DateTimeOffset? KickoffAt,
    [property: Description("Segundo del vídeo del partido en el que empieza, a la décima.")]
    decimal StartSeconds,
    decimal EndSeconds,
    decimal DurationSeconds,
    [property: Description("Lo que ocupa su archivo (un MP4 aparte del partido), en bytes: cuenta una vez aunque la tengan varias cuentas.")]
    long SizeBytes,
    [property: Description("Cuántas cuentas del cuerpo técnico la tienen en su biblioteca.")]
    int StaffCopies,
    [property: Description("Cuántos jugadores la tienen dentro de las que les cubre el club.")]
    int PlayerCopies,
    [property: Description("En cuántas notas a árbitros va adjunta.")]
    int RefereeNotes,
    [property: Description("true si ya se borró el vídeo del partido del que sale: la jugada sigue y sigue ocupando.")]
    bool VideoDeleted,
    [property: Description("Cuándo se guardó por primera vez.")]
    DateTimeOffset CreatedAt);

public sealed record ClubStorageUploadDto(
    Guid UploadId,
    Guid MatchId,
    Guid TeamId,
    string TeamName,
    VideoPart Part,
    [property: Description("Lo que ocupará al terminar: cuenta ya en el espacio de su equipo.")]
    long SizeBytes,
    long ReceivedBytes,
    DateTimeOffset ExpiresAt,
    string UploadedBy);

public sealed record ClubStorageReportDto(
    ClubStorageDto Summary,
    [property: Description("Lo que ocupa cada equipo del club, del que más al que menos.")]
    IReadOnlyList<ClubStorageTeamDto> Teams,
    [property: Description("Cada vídeo del club, del que más ocupa al que menos.")]
    IReadOnlyList<ClubStorageVideoDto> Videos,
    [property: Description("Subidas sin terminar: su tamaño ya está reservado.")]
    IReadOnlyList<ClubStorageUploadDto> Uploads,
    [property: Description("Cada recorte de jugada que cuenta en el espacio de su equipo, del que más ocupa al que menos. Se ven con POST /media/clubs/me/storage/clips/{clipId}/ticket.")]
    IReadOnlyList<ClubStorageClipDto> Clips,
    [property: Description("Recortes de jugadas destacadas de los vídeos del club que cubre el club (los tiene alguien de su cuerpo técnico o un jugador dentro de las que le cubre): cuántos hay. Los que solo cubre la licencia de un jugador, o de quien ya dejó el club, no cuentan.")]
    int Highlights = 0,
    [property: Description("Lo que ocupan esos recortes, en bytes: cuentan en el espacio del equipo aunque se borre el vídeo del que salen.")]
    long HighlightBytes = 0);

public sealed record ClubStorageCheckTeamDto(
    Guid TeamId,
    string TeamName,
    [property: Description("Lo que dice la app que ocupan sus vídeos.")]
    long ExpectedBytes,
    [property: Description("Lo que ocupan sus archivos en Cloudflare R2.")]
    long StoredBytes);

public sealed record ClubStorageCheckIssueDto(
    Guid VideoId,
    string Title,
    string TeamName,
    long ExpectedBytes,
    [property: Description("Lo que mide el archivo en el almacén; null si no está.")]
    long? StoredBytes);

public sealed record ClubStorageCheckDto(
    [property: Description("Dónde se guardan los vídeos (r2 = Cloudflare R2).")]
    string Provider,
    int Videos,
    [property: Description("Vídeos cuyo archivo está en el almacén y mide lo mismo que dice la app.")]
    int Matching,
    [property: Description("Lo que ocupan en el almacén los archivos de los vídeos del club.")]
    long StoredBytes,
    IReadOnlyList<ClubStorageCheckTeamDto> Teams,
    [property: Description("Vídeos cuyo archivo no está en el almacén.")]
    IReadOnlyList<ClubStorageCheckIssueDto> Missing,
    [property: Description("Vídeos cuyo archivo mide distinto de lo que dice la app.")]
    IReadOnlyList<ClubStorageCheckIssueDto> SizeMismatch,
    [property: Description("Archivos de la carpeta del club que no son de ningún vídeo (restos de más de un día): no cuentan en su espacio y los revisa el administrador.")]
    int ExtraFiles,
    long ExtraBytes,
    DateTimeOffset CheckedAt);
