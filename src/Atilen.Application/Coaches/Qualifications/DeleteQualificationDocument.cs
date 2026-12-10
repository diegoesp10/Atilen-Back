using Atilen.Application.Abstractions.Coaches;
using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Domain.Coaches;
using Atilen.Domain.Common;
using FluentValidation;

namespace Atilen.Application.Coaches.Qualifications;

// Quitar el documento de una titulación propia; la titulación se queda.
public sealed record DeleteQualificationDocumentCommand(Guid QualificationId) : ICommand<IReadOnlyList<CoachQualificationDto>>;

internal sealed class DeleteQualificationDocumentValidator : AbstractValidator<DeleteQualificationDocumentCommand>
{
    public DeleteQualificationDocumentValidator() => RuleFor(x => x.QualificationId).NotEmpty();
}

internal sealed class DeleteQualificationDocumentHandler(
    ICurrentUser currentUser,
    ICoachStore coaches,
    ICoachQualificationStore qualifications,
    IQualificationDocumentStorage storage,
    IUnitOfWork unitOfWork,
    TimeProvider clock) : ICommandHandler<DeleteQualificationDocumentCommand, IReadOnlyList<CoachQualificationDto>>
{
    public async Task<IReadOnlyList<CoachQualificationDto>> Handle(DeleteQualificationDocumentCommand command, CancellationToken cancellationToken)
    {
        var coach = await Resolvers.CurrentCoachAsync(currentUser, coaches, cancellationToken);
        var qualification = await CoachQualifications.OwnedAsync(qualifications, coach, command.QualificationId, cancellationToken);

        var removed = qualification.RemoveDocument(clock.GetUtcNow());
        await unitOfWork.SaveChangesAsync(cancellationToken);
        if (removed is not null) await storage.DeleteAsync(removed.StorageKey, CancellationToken.None);

        return await CoachQualifications.ListAsync(qualifications, coach.Id, coach.Id, cancellationToken);
    }
}
