using Atilen.Application.Auth;
using Atilen.Application.Auth.Passkeys;
using Microsoft.AspNetCore.Identity;

namespace Atilen.Infrastructure.Identity;

// Bloqueo de la cuenta tras PasswordPolicy.MaxFailedAttempts intentos fallidos (login, segundo paso del administrador y
// cambio de contraseña). En publicación siempre; en desarrollo y datos falsos se apaga (Lockout:Enabled) para poder
// probar el login sin quedarse fuera 15 minutos.
public sealed class AccountLockoutOptions
{
    public const string SectionName = "Lockout";

    public bool Enabled { get; set; } = true;
}

// El dominio de las passkeys (el «RP ID» de WebAuthn): una passkey solo vale en ese dominio y sus subdominios. Vacío, el de
// cada petición (en desarrollo y datos falsos: localhost o el túnel); en publicación, el de la web («atilen.com»), para
// que valga igual en www y sin www. Nunca una IP: los navegadores no lo admiten.
public sealed class PasskeyOptions
{
    public const string SectionName = "Passkeys";

    public string? ServerDomain { get; set; }

    public string? Domain => string.IsNullOrWhiteSpace(ServerDomain) ? null : ServerDomain.Trim().ToLowerInvariant();

    public bool IsValid => Domain is null || Uri.CheckHostName(Domain) == UriHostNameType.Dns;
}

internal static class IdentitySetup
{
    public static void Configure(IdentityOptions options)
    {
        options.User.RequireUniqueEmail = true;

        options.Password.RequiredLength = PasswordPolicy.MinLength;
        options.Password.RequiredUniqueChars = PasswordPolicy.MinUniqueChars;
        options.Password.RequireDigit = true;
        options.Password.RequireUppercase = true;
        options.Password.RequireLowercase = true;
        options.Password.RequireNonAlphanumeric = true;

        options.Lockout.MaxFailedAccessAttempts = PasswordPolicy.MaxFailedAttempts;
        options.Lockout.DefaultLockoutTimeSpan = PasswordPolicy.LockoutDuration;
        options.Lockout.AllowedForNewUsers = true;

        options.Tokens.EmailConfirmationTokenProvider = VerificationLinkTokenProvider.ProviderName;

        // La versión 3 del esquema trae la tabla de las passkeys (AspNetUserPasskeys). Identity la lee al montar el modelo
        // de EF: ver AppDbContext.OnConfiguring.
        options.Stores.SchemaVersion = IdentitySchemaVersions.Version3;
    }

    // Entrar con huella, cara o el PIN del dispositivo. La persona tiene que verificarse en el dispositivo (no basta con
    // tocar una llave) y la passkey queda guardada en él, para poder entrar sin escribir el email.
    public static void ConfigurePasskeys(IdentityPasskeyOptions options, PasskeyOptions settings)
    {
        options.ServerDomain = settings.Domain;
        options.UserVerificationRequirement = "required";
        options.ResidentKeyRequirement = "required";
        options.AuthenticatorTimeout = PasskeyPolicy.ChallengeLifetime;
    }

    // PBKDF2-HMAC-SHA512 con las iteraciones que recomienda OWASP; los hashes anteriores se rehacen al entrar.
    public static void ConfigureHasher(PasswordHasherOptions options) => options.IterationCount = 210_000;
}
