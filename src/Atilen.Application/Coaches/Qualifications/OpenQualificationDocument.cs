using Atilen.Application.Abstractions.Coaches;
using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Domain.Coaches;
using Atilen.Domain.Common.Errors;

namespace Atilen.Application.Coaches.Qualifications;

// Abrir el documento de una titulación: su dueño siempre; cualquier otra cuenta con sesión, solo si la titulación es
// pública y él enseña el documento. Si no, responde como si no existiera, para no dar pistas de lo que es privado.
public sealed record OpenQualificationDocumentQuery(Guid CoachId, Guid QualificationId) : IQuery<QualificationDocumentFile>;

public sealed record QualificationDocumentFile(Stream Content, string ContentType, string FileName);

internal sealed class OpenQualificationDocumentHandler(
    ICurrentUser currentUser,
    ICoachQualificationStore qualifications,
    IQualificationDocumentStorage storage) : IQueryHandler<OpenQualificationDocumentQuery, QualificationDocumentFile>
{
    public async Task<QualificationDocumentFile> Handle(OpenQualificationDocumentQuery query, CancellationToken cancellationToken)
    {
        if (!currentUser.IsAuthenticated)
            throw new UnauthenticatedException();

        var qualification = await qualifications.GetByIdAsync(query.QualificationId, cancellationToken);
        if (qualification is null || qualification.CoachId != query.CoachId || !qualification.DocumentVisibleTo(currentUser.CoachId)
            || qualification.Document is not { } document)
            throw new NotFoundException(ErrorCode.QualificationDocumentNotFound, query.QualificationId);

        var content = await storage.OpenReadAsync(document.StorageKey, cancellationToken)
            ?? throw new NotFoundException(ErrorCode.QualificationDocumentNotFound, query.QualificationId);

        return new QualificationDocumentFile(content, document.ContentType, document.FileName);
    }
}
