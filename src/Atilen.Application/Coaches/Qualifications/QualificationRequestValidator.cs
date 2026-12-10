using Atilen.Application.Common;
using Atilen.Domain.Coaches;
using Atilen.Domain.Common.Errors;
using FluentValidation;

namespace Atilen.Application.Coaches.Qualifications;

// Lo que se puede comprobar sin el reloj; el tope de los años (este año) lo pone la propia titulación al guardarse.
internal sealed class QualificationRequestValidator : AbstractValidator<QualificationRequest>
{
    public QualificationRequestValidator()
    {
        RuleFor(x => x.Kind).IsInEnum().WithCatalogMessage(ErrorCode.QualificationInvalidKind);
        RuleFor(x => x.Title).NotEmpty().MaximumLength(CoachQualification.TitleMaxLength);
        RuleFor(x => x.Institution).MaximumLength(CoachQualification.InstitutionMaxLength);
        RuleFor(x => x.Details).MaximumLength(CoachQualification.DetailsMaxLength);
        RuleFor(x => x.StartYear).GreaterThanOrEqualTo(CoachQualification.FirstYear)
            .WithCatalogMessage(ErrorCode.QualificationYears, CoachQualification.FirstYear);
        RuleFor(x => x.EndYear).GreaterThanOrEqualTo(CoachQualification.FirstYear)
            .WithCatalogMessage(ErrorCode.QualificationYears, CoachQualification.FirstYear)
            .When(x => !x.InProgress);
        RuleFor(x => x.EndYear).GreaterThanOrEqualTo(x => x.StartYear)
            .WithCatalogMessage(ErrorCode.QualificationYears, CoachQualification.FirstYear)
            .When(x => !x.InProgress && x.StartYear is not null && x.EndYear is not null);
    }
}
