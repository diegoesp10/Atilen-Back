using System.ComponentModel;
using System.Text.Json;
using Atilen.Application.Abstractions.Email;
using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Audit;
using Atilen.Application.Common;
using Atilen.Domain.Audit;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using FluentValidation;

namespace Atilen.Application.Auth.Passkeys;

// Segundo paso: lo que ha creado el dispositivo (su clave pública, firmada sobre el reto) se comprueba y queda guardado. Al
// correo de la cuenta llega el aviso.
public sealed record CompletePasskeyRegistrationCommand(
    [property: Description("El challengeId que dio POST /api/auth/passkeys/registration/options.")]
    string ChallengeId,
    [property: Description("Lo que devuelve navigator.credentials.create(), en JSON (PublicKeyCredential.toJSON()).")]
    JsonElement Credential,
    [property: Description("Nombre para reconocerla en la lista («iPhone», «Portátil del club»); vacío: «Mi dispositivo». Hasta 60 caracteres.")]
    string? Name = null) : ICommand<PasskeyDto>;

internal sealed class CompletePasskeyRegistrationValidator : AbstractValidator<CompletePasskeyRegistrationCommand>
{
    public CompletePasskeyRegistrationValidator()
    {
        RuleFor(x => x.ChallengeId).ChallengeId();
        RuleFor(x => x.Credential).Credential();
        RuleFor(x => x.Name).PasskeyName();
    }
}

internal sealed class CompletePasskeyRegistrationHandler(
    ICurrentUser currentUser,
    IPasskeys passkeys,
    IAccountEmails emails,
    IEmailOutbox outbox,
    IAuditLog audit,
    IUnitOfWork unitOfWork,
    TimeProvider clock) : ICommandHandler<CompletePasskeyRegistrationCommand, PasskeyDto>
{
    public async Task<PasskeyDto> Handle(CompletePasskeyRegistrationCommand command, CancellationToken cancellationToken)
    {
        var userId = PasskeyAccess.AccountOf(currentUser);

        // Otra pestaña ha podido añadir una mientras tanto.
        if (await passkeys.CountAsync(userId, cancellationToken) >= PasskeyPolicy.MaxPerAccount)
            throw new ConflictException(ErrorCode.AuthPasskeyLimit, PasskeyPolicy.MaxPerAccount);

        var passkey = await passkeys.CompleteRegistrationAsync(
            userId, command.ChallengeId, command.Credential.GetRawText(), PasskeyPolicy.CleanName(command.Name), cancellationToken);

        if ((await emails.GetAsync([userId], cancellationToken)).GetValueOrDefault(userId) is { } email)
            outbox.Enqueue(PasskeyEmails.Added(email, passkey.Name, clock.GetUtcNow(), outbox.WebLink(PasskeyEmails.SettingsPath)));
        await audit.RecordAsync(AuditAction.PasskeyAdded, $"Dispositivo añadido para entrar con huella o cara: «{passkey.Name}»", cancellationToken: cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return passkey.ToDto();
    }
}
