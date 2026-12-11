using System.ComponentModel;
using Atilen.Application.Abstractions.Alerts;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Admin.Alerts;
using Atilen.Domain.Common;
using Atilen.Domain.Pilot;
using FluentValidation;

namespace Atilen.Application.Pilot;

public sealed record SubmitPilotRequestCommand(
    string ClubName,
    string ContactName,
    [property: Description("Cargo en el club (presidencia, coordinación, entrenador...); opcional.")]
    string? Role,
    string Email,
    string? Phone,
    [property: Description("Equipos y categorías que lo usarían; opcional.")]
    string? Teams,
    string? Message,
    [property: Description("Déjalo vacío: es una trampa para los robots (si llega con algo, no se guarda nada).")]
    string? Website) : ICommand<bool>;

internal sealed class SubmitPilotRequestValidator : AbstractValidator<SubmitPilotRequestCommand>
{
    public SubmitPilotRequestValidator()
    {
        RuleFor(x => x.ClubName).NotEmpty().WithMessage("Escribe el nombre del club.").MaximumLength(PilotRequest.NameMaxLength);
        RuleFor(x => x.ContactName).NotEmpty().WithMessage("Escribe tu nombre.").MaximumLength(PilotRequest.NameMaxLength);
        RuleFor(x => x.Role).MaximumLength(PilotRequest.RoleMaxLength);
        RuleFor(x => x.Email).NotEmpty().MaximumLength(PilotRequest.EmailMaxLength).EmailAddress().WithMessage("Escribe un correo en el que podamos contestarte.");
        RuleFor(x => x.Phone).MaximumLength(PilotRequest.PhoneMaxLength).Matches(@"^[0-9 +().-]*$").WithMessage("Escribe el teléfono solo con números.");
        RuleFor(x => x.Teams).MaximumLength(PilotRequest.TeamsMaxLength);
        RuleFor(x => x.Message).MaximumLength(PilotRequest.MessageMaxLength);
    }
}

// Público y sin cuenta. Responde lo mismo pase lo que pase (que nadie sepa qué correos han escrito): un robot que rellena
// la trampa y quien lo vuelve a mandar con una solicitud abierta en el último mes no guardan nada; lo demás se guarda y
// avisa al administrador.
internal sealed class SubmitPilotRequestHandler(IPilotRequestStore requests, IAdminAlerts alerts, IUnitOfWork unitOfWork, TimeProvider clock)
    : ICommandHandler<SubmitPilotRequestCommand, bool>
{
    private static readonly TimeSpan Repeat = TimeSpan.FromDays(30);

    public async Task<bool> Handle(SubmitPilotRequestCommand command, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(command.Website)) return false;

        var now = clock.GetUtcNow();
        var email = command.Email.Trim().ToLowerInvariant();
        if (await requests.HasOpenSinceAsync(email, now - Repeat, cancellationToken)) return false;

        var request = PilotRequest.Submit(command.ClubName.Trim(), command.ContactName.Trim(), command.Role?.Trim(), email,
            command.Phone?.Trim(), command.Teams?.Trim(), command.Message?.Trim(), now);
        requests.Add(request);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await alerts.RaiseAsync(AdminAlertCatalog.PilotRequested(request), cancellationToken);
        return true;
    }
}
