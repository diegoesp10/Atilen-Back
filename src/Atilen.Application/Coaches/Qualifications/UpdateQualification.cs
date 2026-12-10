using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Domain.Coaches;
using Atilen.Domain.Common;
using FluentValidation;

namespace Atilen.Application.Coaches.Qualifications;

// Cambiar una titulación propia: lo escrito y quién la ve. El documento, si lo tiene, se queda.
public sealed record UpdateQualificationCommand(Guid QualificationId, QualificationRequest Fields) : ICommand<IReadOnlyList<CoachQualificationDto>>;

internal sealed class UpdateQualificationValidator : AbstractValidator<UpdateQualificationCommand>
{
    public UpdateQualificationValidator()
    {
        RuleFor(x => x.QualificationId).NotEmpty();
        RuleFor(x => x.Fields).NotNull().SetValidator(new QualificationRequestValidator());
    }
}

internal sealed class UpdateQualificationHandler(
    ICurrentUser currentUser,
    ICoachStore coaches,
    ICoachQualificationStore qualifications,
    IUnitOfWork unitOfWork,
    TimeProvider clock) : ICommandHandler<UpdateQualificationCommand, IReadOnlyList<CoachQualificationDto>>
{
    public async Task<IReadOnlyList<CoachQualificationDto>> Handle(UpdateQualificationCommand command, CancellationToken cancellationToken)
    {
        var coach = await Resolvers.CurrentCoachAsync(currentUser, coaches, cancellationToken);
        var qualification = await CoachQualifications.OwnedAsync(qualifications, coach, command.QualificationId, cancellationToken);

        qualification.Update(CoachQualifications.Entry(command.Fields), CoachQualifications.Visibility(command.Fields), clock.GetUtcNow());
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return await CoachQualifications.ListAsync(qualifications, coach.Id, coach.Id, cancellationToken);
    }
}
