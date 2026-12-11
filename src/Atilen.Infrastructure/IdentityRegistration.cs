using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Auth;
using Atilen.Infrastructure.Identity;
using Atilen.Infrastructure.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace Atilen.Infrastructure;

internal static class IdentityRegistration
{
    public static void AddIdentity(this IServiceCollection services, IConfiguration configuration)
    {
        services
            .AddIdentityCore<ApplicationUser>(IdentitySetup.Configure)
            .AddRoles<IdentityRole<Guid>>()
            .AddEntityFrameworkStores<AppDbContext>()
            .AddPasswordValidator<PasswordRulesValidator>()
            .AddTokenProvider<AuthenticatorTokenProvider<ApplicationUser>>(TokenOptions.DefaultAuthenticatorProvider)
            // El del enlace para poner una contraseña nueva: firmado y cifrado con Data Protection, caduca a la hora y deja
            // de valer en cuanto cambia la contraseña (lleva la SecurityStamp).
            .AddTokenProvider<DataProtectorTokenProvider<ApplicationUser>>(TokenOptions.DefaultProvider)
            // El del enlace para verificar la cuenta: igual, pero dura 7 días.
            .AddTokenProvider<VerificationLinkTokenProvider>(VerificationLinkTokenProvider.ProviderName);

        services.Configure<DataProtectionTokenProviderOptions>(o => o.TokenLifespan = PasswordPolicy.ResetLinkLifetime);
        services.Configure<PasswordHasherOptions>(IdentitySetup.ConfigureHasher);
        services.AddSingleton<SessionStamps>();

        // Las claves de Data Protection firman los enlaces de la contraseña nueva (1 hora) y el billete del segundo paso
        // del administrador (5 minutos). Con DataProtection:KeysDirectory se guardan ahí (en Docker, un volumen que solo
        // monta la API), y un reinicio no deja sin valor los enlaces ya mandados; en Windows, además, cifradas con DPAPI.
        // Sin él, donde las deja el sistema: en Windows, el perfil del usuario; en un contenedor, solo en memoria.
        var dataProtection = services.AddDataProtection().SetApplicationName("Atilen");
        if (configuration["DataProtection:KeysDirectory"] is { Length: > 0 } keysDirectory)
        {
            dataProtection.PersistKeysToFileSystem(new DirectoryInfo(Path.GetFullPath(keysDirectory)));
            if (OperatingSystem.IsWindows()) dataProtection.ProtectKeysWithDpapi();
        }

        services.AddOptions<JwtOptions>()
            .Bind(configuration.GetSection(JwtOptions.SectionName))
            .Validate(o => !string.IsNullOrWhiteSpace(o.Key) && o.Key.Length >= 32,
                "Jwt:Key debe configurarse con al menos 32 caracteres (user-secrets o variable de entorno).")
            .ValidateOnStart();

        services.AddOptions<AdminOptions>().Bind(configuration.GetSection(AdminOptions.SectionName));
        services.AddOptions<AccountLockoutOptions>().Bind(configuration.GetSection(AccountLockoutOptions.SectionName));
        services.AddOptions<Atilen.Application.Clubs.Invitations.RegistrationOptions>()
            .Bind(configuration.GetSection(Atilen.Application.Clubs.Invitations.RegistrationOptions.SectionName));

        services.AddScoped<IIdentityService, IdentityService>();
        services.AddScoped<IAdminSecondFactor, AdminSecondFactor>();
        services.AddScoped<IAccountEmails, AccountEmails>();
        services.AddSingleton<ITokenService, JwtTokenService>();
        services.AddScoped<IAuthSessions, AuthSessions>();

        // Entrar con huella o cara (passkeys de WebAuthn). AddIdentityCore no registra el PasskeyHandler (va con
        // AddSignInManager, que aquí no se usa).
        services.AddOptions<PasskeyOptions>()
            .Bind(configuration.GetSection(PasskeyOptions.SectionName))
            .Validate(o => o.IsValid, "Passkeys:ServerDomain debe ser solo el dominio de la web (atilen.com), sin https:// ni puerto, o quedar vacío.")
            .ValidateOnStart();
        services.AddOptions<IdentityPasskeyOptions>()
            .Configure<IOptions<PasskeyOptions>>((options, settings) => IdentitySetup.ConfigurePasskeys(options, settings.Value));
        services.AddHttpContextAccessor();
        services.TryAddScoped<IPasskeyHandler<ApplicationUser>, PasskeyHandler<ApplicationUser>>();
        services.AddSingleton<PasskeyChallenges>();
        services.AddScoped<IPasskeys, Passkeys>();
    }
}
