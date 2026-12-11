using System.Text.Json;
using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Common;
using Atilen.Domain.Common.Errors;
using FluentValidation;

namespace Atilen.Application.Auth.Passkeys;

// Entrar con huella o cara es opcional: la contraseña sigue valiendo siempre y es la forma de recuperar la cuenta.
public static class PasskeyPolicy
{
    public const int MaxPerAccount = 10;
    public const int NameMaxLength = 60;
    public const string DefaultName = "Mi dispositivo";

    // Lo que devuelve el navegador ocupa unos pocos KB (más con el certificado de una llave de seguridad).
    public const int CredentialMaxLength = 32 * 1024;
    public const int ChallengeIdMaxLength = 64;

    public static readonly TimeSpan ChallengeLifetime = TimeSpan.FromMinutes(5);

    public static string CleanName(string? name) =>
        string.IsNullOrWhiteSpace(name) ? DefaultName : name.Trim();
}

internal static class PasskeyAccess
{
    // Las passkeys son de las cuentas con perfil (club, técnico o jugador); el administrador entra con su segundo paso.
    public static Guid AccountOf(ICurrentUser user)
    {
        if (!user.IsAuthenticated || user.UserId is not { } userId) throw new UnauthenticatedException();
        if (user.IsAdmin || user.AccountType is null) throw new ForbiddenException(ErrorCode.AuthAdminReadOnly);
        return userId;
    }
}

internal static class PasskeyRules
{
    public static void ChallengeId<T>(this IRuleBuilder<T, string> rule) =>
        rule.NotEmpty().MaximumLength(PasskeyPolicy.ChallengeIdMaxLength);

    // Un objeto JSON (lo que da PublicKeyCredential.toJSON()), de un tamaño razonable.
    public static void Credential<T>(this IRuleBuilder<T, JsonElement> rule) =>
        rule.Must(c => c.ValueKind == JsonValueKind.Object && c.GetRawText().Length <= PasskeyPolicy.CredentialMaxLength)
            .WithCatalogMessage(ErrorCode.RequestInvalidBody);

    public static void PasskeyName<T>(this IRuleBuilder<T, string?> rule) =>
        rule.MaximumLength(PasskeyPolicy.NameMaxLength).WithCatalogMessage(ErrorCode.CommonTooLong, "Nombre", PasskeyPolicy.NameMaxLength);
}
