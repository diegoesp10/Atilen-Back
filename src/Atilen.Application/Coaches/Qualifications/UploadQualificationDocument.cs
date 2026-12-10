using Atilen.Application.Abstractions.Coaches;
using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Clubs.ManageTeams;
using Atilen.Application.Common;
using Atilen.Domain.Coaches;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using FluentValidation;

namespace Atilen.Application.Coaches.Qualifications;

// El técnico sube el documento que acredita una titulación suya (PDF o imagen). Uno por titulación: el nuevo sustituye al
// que hubiera.
public sealed record UploadQualificationDocumentCommand(Guid QualificationId, CrestUpload File) : ICommand<IReadOnlyList<CoachQualificationDto>>;

internal sealed class UploadQualificationDocumentValidator : AbstractValidator<UploadQualificationDocumentCommand>
{
    public UploadQualificationDocumentValidator()
    {
        RuleFor(x => x.QualificationId).NotEmpty();
        RuleFor(x => x.File).NotNull();
        RuleFor(x => x.File.Length).GreaterThan(0).WithCatalogMessage(ErrorCode.FileEmpty)
            .LessThanOrEqualTo(QualificationDocument.MaxBytes).WithCatalogMessage(ErrorCode.QualificationDocumentTooLarge)
            .When(x => x.File is not null);
        RuleFor(x => x.File.ContentType).Must(DocumentFiles.ContentTypes.Contains).WithCatalogMessage(ErrorCode.QualificationDocumentFormat)
            .When(x => x.File is not null);
    }
}

internal sealed class UploadQualificationDocumentHandler(
    ICurrentUser currentUser,
    ICoachStore coaches,
    ICoachQualificationStore qualifications,
    IQualificationDocumentStorage storage,
    IUnitOfWork unitOfWork,
    TimeProvider clock) : ICommandHandler<UploadQualificationDocumentCommand, IReadOnlyList<CoachQualificationDto>>
{
    public async Task<IReadOnlyList<CoachQualificationDto>> Handle(UploadQualificationDocumentCommand command, CancellationToken cancellationToken)
    {
        var coach = await Resolvers.CurrentCoachAsync(currentUser, coaches, cancellationToken);
        var qualification = await CoachQualifications.OwnedAsync(qualifications, coach, command.QualificationId, cancellationToken);

        // Lo leído manda, no la longitud que declara la petición.
        using var buffer = new MemoryStream();
        await command.File.Content.CopyToAsync(buffer, cancellationToken);
        if (buffer.Length == 0)
            throw new DomainException(ErrorCode.FileEmpty);
        if (buffer.Length > QualificationDocument.MaxBytes)
            throw new DomainException(ErrorCode.QualificationDocumentTooLarge);

        var contentType = command.File.ContentType.ToLowerInvariant();
        if (!DocumentSignature.Matches(buffer.GetBuffer().AsSpan(0, (int)buffer.Length), contentType))
            throw new DomainException(ErrorCode.QualificationDocumentFormat);

        var content = buffer.ToArray();
        var key = await storage.SaveAsync(qualification.Id, content, contentType, cancellationToken);
        QualificationDocument? previous;
        try
        {
            var now = clock.GetUtcNow();
            previous = qualification.AttachDocument(QualificationDocument.Create(command.File.FileName, contentType, content.Length, key, now), now);
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            // Sin fila que lo enseñe el fichero no lo vería nadie: no se deja huérfano.
            await storage.DeleteAsync(key, CancellationToken.None);
            throw;
        }

        if (previous is not null) await storage.DeleteAsync(previous.StorageKey, CancellationToken.None);
        return await CoachQualifications.ListAsync(qualifications, coach.Id, coach.Id, cancellationToken);
    }
}
