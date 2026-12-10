using System.ComponentModel;
using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Audit;
using Atilen.Application.Common;
using Atilen.Domain.Audit;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using FluentValidation;

namespace Atilen.Application.Admin;

public sealed record AdminLoginCommand(
    [property: Description("Nombre de usuario del administrador (Admin:UserName).")]
    string UserName,
    [property: Description("Contraseña.")]
    string Password) : ICommand<AdminAuthResponse>;

public sealed record AdminVerifyMfaCommand(
    [property: Description("El billete que devolvió el login (mfa.ticket).")]
    string Ticket,
    [property: Description("Código de 6 cifras de la app de autenticación (Microsoft Authenticator o cualquier TOTP).")]
    string Code) : ICommand<AdminAuthResponse>;

// Sin segundo paso, el token. Con el MFA de publicación, el login no da token: da el reto (Mfa) y el token llega al
// verificar el código.
public sealed record AdminAuthResponse(string? AccessToken, DateTimeOffset? ExpiresAt, string UserName, AdminMfaChallenge? Mfa = null);

public sealed record AdminMfaChallenge(
    [property: Description("Billete de un solo uso que prueba que la contraseña era buena; caduca en 5 minutos.")]
    string Ticket,
    DateTimeOffset ExpiresAt,
    [property: Description("Solo la primera vez (o tras Admin:ResetMfa): la clave para dar de alta la cuenta en la app.")]
    AdminMfaSetup? Setup);

public sealed record AdminMfaSetup(
    [property: Description("Clave secreta en base32, en grupos de 4, para escribirla a mano en la app.")]
    string SharedKey,
    [property: Description("otpauth://totp/... para el código QR.")]
    string AuthenticatorUri);

internal sealed class AdminLoginValidator : AbstractValidator<AdminLoginCommand>
{
    public AdminLoginValidator()
    {
        RuleFor(x => x.UserName).NotEmpty().MaximumLength(256);
        RuleFor(x => x.Password).NotEmpty();
    }
}

internal sealed class AdminVerifyMfaValidator : AbstractValidator<AdminVerifyMfaCommand>
{
    public AdminVerifyMfaValidator()
    {
        RuleFor(x => x.Ticket).NotEmpty().MaximumLength(2048);
        RuleFor(x => x.Code).NotEmpty().MaximumLength(16);
    }
}

internal sealed class AdminLoginHandler(
    IIdentityService identity,
    ITokenService tokens,
    IAdminSecondFactor secondFactor,
    AdminSignInAudit audit) : ICommandHandler<AdminLoginCommand, AdminAuthResponse>
{
    public async Task<AdminAuthResponse> Handle(AdminLoginCommand command, CancellationToken cancellationToken)
    {
        var userName = command.UserName.Trim();
        if (await identity.ValidateAdminAsync(userName, command.Password, secondFactor.Required, cancellationToken) is not { } userId)
        {
            await audit.FailedAsync(null, userName, "Usuario o contraseña incorrectos (o usuario bloqueado)", cancellationToken);
            throw new InvalidCredentialsException(ErrorCode.AdminInvalidCredentials);
        }

        if (secondFactor.Required)
            return new AdminAuthResponse(null, null, userName, await secondFactor.ChallengeAsync(userId, userName, cancellationToken));

        var token = tokens.CreateAdminToken(userId, userName, await identity.GetSessionStampAsync(userId, cancellationToken));
        await audit.SucceededAsync(userId, userName, "Con usuario y contraseña", cancellationToken);
        return new AdminAuthResponse(token.AccessToken, token.ExpiresAt, userName);
    }
}

internal sealed class AdminVerifyMfaHandler(
    IIdentityService identity,
    ITokenService tokens,
    IAdminSecondFactor secondFactor,
    AdminSignInAudit audit) : ICommandHandler<AdminVerifyMfaCommand, AdminAuthResponse>
{
    public async Task<AdminAuthResponse> Handle(AdminVerifyMfaCommand command, CancellationToken cancellationToken)
    {
        VerifiedAdmin admin;
        try
        {
            admin = await secondFactor.VerifyAsync(command.Ticket, command.Code, cancellationToken);
        }
        catch (ValidationException)
        {
            await audit.FailedAsync(null, null, "Segundo paso: código incorrecto", cancellationToken);
            throw;
        }
        catch (CodedException ex)
        {
            await audit.FailedAsync(null, null, $"Segundo paso: {ex.Message}", cancellationToken);
            throw;
        }
        var token = tokens.CreateAdminToken(admin.UserId, admin.UserName, await identity.GetSessionStampAsync(admin.UserId, cancellationToken));
        await audit.SucceededAsync(admin.UserId, admin.UserName, "Con usuario, contraseña y código de la app de autenticación", cancellationToken);
        return new AdminAuthResponse(token.AccessToken, token.ExpiresAt, admin.UserName);
    }
}

// Las entradas del administrador, buenas y fallidas, con el usuario escrito: un intento de entrar en la administración
// es lo primero que se mira si algo va mal. Se guardan aunque la petición acabe en error.
internal sealed class AdminSignInAudit(IAuditLog audit, IUnitOfWork unitOfWork)
{
    public Task SucceededAsync(Guid userId, string userName, string how, CancellationToken cancellationToken) =>
        SaveAsync(AuditAction.AdminSignIn, new AuditActor(AuditActorKind.Admin, userId, $"{AuditLog.AdminName} ({userName})"), how, cancellationToken);

    public Task FailedAsync(Guid? userId, string? userName, string why, CancellationToken cancellationToken) =>
        SaveAsync(
            AuditAction.AdminSignInFailed,
            new AuditActor(AuditActorKind.Admin, userId, userName is null ? AuditLog.AdminName : $"{AuditLog.AdminName} ({userName})"),
            why,
            cancellationToken);

    private async Task SaveAsync(AuditAction action, AuditActor actor, string summary, CancellationToken cancellationToken)
    {
        audit.Record(action, actor, summary);
        await unitOfWork.SaveChangesAsync(cancellationToken);
    }
}
