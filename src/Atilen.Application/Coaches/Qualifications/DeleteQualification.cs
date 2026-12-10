using Atilen.Application.Abstractions.Coaches;
using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Domain.Coaches;
using Atilen.Domain.Common;
using FluentValidation;

namespace Atilen.Application.Coaches.Qualifications;

// Borrar una titulación propia, con su documento.
public sealed record DeleteQualificationCommand(Guid QualificationId) : ICommand<IReadOnlyList<CoachQualificationDto>>;

internal sealed class DeleteQualificationValidator : AbstractValidator<DeleteQualificationCommand>
{
    public DeleteQualificationValidator() => RuleFor(x => x.QualificationId).NotEmpty();
}

internal sealed class DeleteQualificationHandler(
    ICurrentUser currentUser,
    ICoachStore coaches,
    ICoachQualificationStore qualifications,
    IQualificationDocumentStorage storage,
    IUnitOfWork unitOfWork) : ICommandHandler<DeleteQualificationCommand, IReadOnlyList<CoachQualificationDto>>
{
    public async Task<IReadOnlyList<CoachQualificationDto>> Handle(DeleteQualificationCommand command, CancellationToken cancellationToken)
    {
        var coach = await Resolvers.CurrentCoachAsync(currentUser, coaches, cancellationToken);
        var qualification = await CoachQualifications.OwnedAsync(qualifications, coach, command.QualificationId, cancellationToken);

        qualifications.Remove(qualification);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        // El fichero, solo cuando ya no hay fila que lo enseñe.
        if (qualification.Document is { } document) await storage.DeleteAsync(document.StorageKey, CancellationToken.None);

        return await CoachQualifications.ListAsync(qualifications, coach.Id, coach.Id, cancellationToken);
    }
}
