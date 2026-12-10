using System.ComponentModel;
using Atilen.Domain.Coaches;

namespace Atilen.Application.Coaches.Qualifications;

[Description("Titulación de un miembro del cuerpo técnico, como en un currículum. En tu perfil ves todas las tuyas; en el de otro, solo las que ha hecho públicas.")]
public sealed record CoachQualificationDto(
    Guid Id,
    [property: Description("CoachingLicense (título de entrenador), OfficialStudies (grado, ciclo formativo...), Postgraduate (máster o posgrado), Course (curso o certificado) u Other.")]
    QualificationKind Kind,
    [property: Description("El tipo en palabras, tal como se enseña.")]
    string KindLabel,
    [property: Description("Nombre del título: «Licencia UEFA A», «Grado en Fisioterapia»...")]
    string Title,
    [property: Description("Dónde la hizo: escuela, federación, universidad...; null si no lo ha puesto.")]
    string? Institution,
    int? StartYear,
    [property: Description("Año en que la obtuvo; null si la está cursando o no lo ha puesto.")]
    int? EndYear,
    [property: Description("true mientras la está cursando.")]
    bool InProgress,
    string? Details,
    [property: Description("Sale en su perfil para cualquier cuenta con sesión. En las de otro técnico siempre es true: solo se ven las públicas.")]
    bool IsPublic,
    [property: Description("Quien vea su perfil puede abrir el documento (si la titulación es pública).")]
    bool ShowsDocument,
    [property: Description("Documento que la acredita; null si no tiene o si su dueño no lo enseña.")]
    QualificationDocumentDto? Document);

public sealed record QualificationDocumentDto(
    string FileName,
    string ContentType,
    long SizeBytes,
    DateTimeOffset UploadedAt,
    [property: Description("Dirección para abrirlo o descargarlo con la sesión iniciada (no se guarda en caché).")]
    string Url);

[Description("Lo que escribe el técnico de una titulación, al añadirla y al cambiarla.")]
public sealed record QualificationRequest(
    [property: Description("CoachingLicense (título de entrenador), OfficialStudies (grado, ciclo formativo...), Postgraduate (máster o posgrado), Course (curso o certificado) u Other.")]
    QualificationKind Kind,
    [property: Description("Nombre del título, hasta 120 caracteres.")]
    string Title,
    [property: Description("Dónde la hizo (escuela, federación o universidad, y ciudad), hasta 120 caracteres; opcional.")]
    string? Institution,
    [property: Description("Año en que la empezó, de 1950 a este año; opcional.")]
    int? StartYear,
    [property: Description("Año en que la obtuvo, de 1950 a este año y no antes que el de inicio; opcional. Se ignora mientras la cursa.")]
    int? EndYear,
    [property: Description("true si la está cursando.")]
    bool InProgress,
    [property: Description("Especialidad, horas, número de colegiado...; hasta 500 caracteres, opcional.")]
    string? Details,
    [property: Description("true para que salga en tu perfil para cualquier cuenta con sesión; false (de entrada) para verla solo tú.")]
    bool IsPublic,
    [property: Description("true para que quien vea tu perfil pueda abrir también el documento; solo cuenta si es pública.")]
    bool ShowsDocument);
