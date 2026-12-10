using Atilen.Application.Common;
using Atilen.Domain.Coaches;
using Atilen.Domain.Common.Errors;

namespace Atilen.Application.Coaches.Qualifications;

// Lo que comparten los casos de uso de las titulaciones: leerlas para quien mira (todas si son suyas, las públicas si no),
// en el orden de un currículum, y encontrar una del propio técnico.
internal static class CoachQualifications
{
    public static string Label(QualificationKind kind) => kind switch
    {
        QualificationKind.CoachingLicense => "Título de entrenador",
        QualificationKind.OfficialStudies => "Estudios oficiales",
        QualificationKind.Postgraduate => "Máster o posgrado",
        QualificationKind.Course => "Curso o certificado",
        _ => "Otra titulación",
    };

    public static QualificationEntry Entry(QualificationRequest request) => new(
        request.Kind, request.Title, request.Institution, request.StartYear, request.EndYear, request.InProgress, request.Details);

    public static QualificationVisibility Visibility(QualificationRequest request) => new(request.IsPublic, request.ShowsDocument);

    public static async Task<IReadOnlyList<CoachQualificationDto>> ListAsync(
        ICoachQualificationStore store, Guid coachId, Guid? viewerCoachId, CancellationToken cancellationToken)
    {
        var all = await store.GetByCoachAsync(coachId, cancellationToken);
        return InDisplayOrder(all.Where(q => q.IsVisibleTo(viewerCoachId))).Select(q => ToDto(q, viewerCoachId)).ToList();
    }

    public static async Task<CoachQualification> OwnedAsync(
        ICoachQualificationStore store, Coach coach, Guid qualificationId, CancellationToken cancellationToken)
    {
        var qualification = await store.GetByIdAsync(qualificationId, cancellationToken);
        return qualification is not null && qualification.CoachId == coach.Id
            ? qualification
            : throw new NotFoundException(ErrorCode.QualificationNotFound, qualificationId);
    }

    public static string DocumentUrl(CoachQualification qualification) =>
        $"/api/coaches/{qualification.CoachId}/qualifications/{qualification.Id}/document";

    // Como en un currículum: lo que cursa ahora arriba y luego lo más reciente primero.
    private static IEnumerable<CoachQualification> InDisplayOrder(IEnumerable<CoachQualification> qualifications) => qualifications
        .OrderByDescending(q => q.InProgress)
        .ThenByDescending(q => q.EndYear ?? q.StartYear ?? 0)
        .ThenByDescending(q => q.StartYear ?? 0)
        .ThenByDescending(q => q.CreatedAt);

    private static CoachQualificationDto ToDto(CoachQualification q, Guid? viewerCoachId) => new(
        q.Id, q.Kind, Label(q.Kind), q.Title, q.Institution, q.StartYear, q.EndYear, q.InProgress, q.Details,
        q.IsPublic, q.ShowsDocument,
        q.DocumentVisibleTo(viewerCoachId) && q.Document is { } d
            ? new QualificationDocumentDto(d.FileName, d.ContentType, d.SizeBytes, d.UploadedAt, DocumentUrl(q))
            : null);
}
