using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Domain.Coaches;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using FluentValidation;

namespace Atilen.Application.Coaches.Qualifications;

// El técnico añade una titulación a su perfil. Si no dice lo contrario, de entrada solo la ve él.
public sealed record AddQualificationCommand(QualificationRequest Fields) : ICommand<IReadOnlyList<CoachQualificationDto>>;

internal sealed class AddQualificationValidator : AbstractValidator<AddQualificationCommand>
{
    public AddQualificationValidator() => RuleFor(x => x.Fields).NotNull().SetValidator(new QualificationRequestValidator());
}

internal sealed class AddQualificationHandler(
    ICurrentUser currentUser,
    ICoachStore coaches,
    ICoachQualificationStore qualifications,
    IUnitOfWork unitOfWork,
    TimeProvider clock) : ICommandHandler<AddQualificationCommand, IReadOnlyList<CoachQualificationDto>>
{
    public async Task<IReadOnlyList<CoachQualificationDto>> Handle(AddQualificationCommand command, CancellationToken cancellationToken)
    {
        var coach = await Resolvers.CurrentCoachAsync(currentUser, coaches, cancellationToken);
        if (await qualifications.CountByCoachAsync(coach.Id, cancellationToken) >= CoachQualification.MaxPerCoach)
            throw new ConflictException(ErrorCode.QualificationLimit, CoachQualification.MaxPerCoach);

        qualifications.Add(CoachQualification.Create(
            coach.Id, CoachQualifications.Entry(command.Fields), CoachQualifications.Visibility(command.Fields), clock.GetUtcNow()));
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return await CoachQualifications.ListAsync(qualifications, coach.Id, coach.Id, cancellationToken);
    }
}
