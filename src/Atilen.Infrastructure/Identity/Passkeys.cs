using System.Buffers.Text;
using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Auth.Passkeys;
using Atilen.Application.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using static Atilen.Infrastructure.Identity.PasskeyChallenges;

namespace Atilen.Infrastructure.Identity;

// Passkeys con lo que trae Identity (.NET 10): PasskeyHandler hace las comprobaciones de WebAuthn (reto, origen, dominio,
// firma, contador y que el dispositivo haya verificado a la persona) y el UserStore las guarda en AspNetUserPasskeys (clave
// pública, contador, si está sincronizada y su nombre; nada biométrico). No se usan los métodos de SignInManager: guardan el
// reto en una cookie de autenticación y esta API va con JWT; aquí el reto se queda en el servidor (PasskeyChallenges).
internal sealed class Passkeys(
    UserManager<ApplicationUser> users,
    IPasskeyHandler<ApplicationUser> handler,
    PasskeyChallenges challenges,
    AppDbContext db,
    IHttpContextAccessor http,
    ILogger<Passkeys> logger) : IPasskeys
{
    private const int MaxIdLength = 1400;

    private HttpContext Request => http.HttpContext ?? throw new InvalidOperationException("Las passkeys solo se usan dentro de una petición.");

    public Task<int> CountAsync(Guid userId, CancellationToken cancellationToken) =>
        db.UserPasskeys.CountAsync(p => p.UserId == userId, cancellationToken);

    public async Task<PasskeyCeremony> BeginRegistrationAsync(Guid userId, string email, string displayName, CancellationToken cancellationToken)
    {
        // Las que ya tiene la cuenta van en excludeCredentials: el mismo dispositivo no se da de alta dos veces.
        var options = await handler.MakeCreationOptionsAsync(
            new PasskeyUserEntity { Id = userId.ToString(), Name = email, DisplayName = displayName }, Request);
        var state = options.AttestationState ?? throw new InvalidOperationException("Identity no ha devuelto el estado del alta.");
        return new PasskeyCeremony(challenges.Issue(Purpose.Registration, userId, state), options.CreationOptionsJson);
    }

    public async Task<StoredPasskey> CompleteRegistrationAsync(
        Guid userId, string challengeId, string credentialJson, string name, CancellationToken cancellationToken)
    {
        var state = challenges.Take(Purpose.Registration, userId, challengeId)
            ?? throw new ConflictException(ErrorCode.AuthPasskeyExpired);

        var result = await handler.PerformAttestationAsync(new PasskeyAttestationContext
        {
            HttpContext = Request,
            CredentialJson = credentialJson,
            AttestationState = state,
        });
        if (!result.Succeeded || result.UserEntity.Id != userId.ToString())
        {
            logger.LogInformation(result.Failure, "Alta de passkey rechazada en la cuenta {UserId}", userId);
            throw new ConflictException(ErrorCode.AuthPasskeyRejected);
        }

        var user = await RequireAsync(userId);
        var passkey = result.Passkey;
        passkey.Name = name;
        Ensure(await users.AddOrUpdatePasskeyAsync(user, passkey), userId);
        return ToStored(passkey);
    }

    public async Task<PasskeyCeremony> BeginSignInAsync(CancellationToken cancellationToken)
    {
        // Sin cuenta: allowCredentials vacío y el navegador ofrece las passkeys que tenga para este dominio.
        var options = await handler.MakeRequestOptionsAsync(null, Request);
        var state = options.AssertionState ?? throw new InvalidOperationException("Identity no ha devuelto el estado de la entrada.");
        return new PasskeyCeremony(challenges.Issue(Purpose.SignIn, null, state), options.RequestOptionsJson);
    }

    public async Task<Guid?> CompleteSignInAsync(string challengeId, string credentialJson, CancellationToken cancellationToken)
    {
        var state = challenges.Take(Purpose.SignIn, null, challengeId)
            ?? throw new ConflictException(ErrorCode.AuthPasskeyExpired);

        var result = await handler.PerformAssertionAsync(new PasskeyAssertionContext
        {
            HttpContext = Request,
            CredentialJson = credentialJson,
            AssertionState = state,
        });
        if (!result.Succeeded)
        {
            logger.LogInformation(result.Failure, "Entrada con passkey rechazada");
            return null;
        }

        // El contador de firmas y si está sincronizada, al día: así se nota si alguien clona la passkey.
        Ensure(await users.AddOrUpdatePasskeyAsync(result.User, result.Passkey), result.User.Id);
        return result.User.Id;
    }

    public async Task<IReadOnlyList<StoredPasskey>> ListAsync(Guid userId, CancellationToken cancellationToken)
    {
        if (await users.FindByIdAsync(userId.ToString()) is not { } user) return [];
        return (await users.GetPasskeysAsync(user)).Select(ToStored).ToList();
    }

    public async Task<StoredPasskey?> RenameAsync(Guid userId, string passkeyId, string name, CancellationToken cancellationToken)
    {
        if (await FindAsync(userId, passkeyId) is not ({ } user, { } passkey)) return null;
        passkey.Name = name;
        Ensure(await users.AddOrUpdatePasskeyAsync(user, passkey), userId);
        return ToStored(passkey);
    }

    public async Task<StoredPasskey?> RemoveAsync(Guid userId, string passkeyId, CancellationToken cancellationToken)
    {
        if (await FindAsync(userId, passkeyId) is not ({ } user, { } passkey)) return null;

        Ensure(await users.RemovePasskeyAsync(user, passkey.CredentialId), userId);
        return ToStored(passkey);
    }

    private async Task<(ApplicationUser User, UserPasskeyInfo Passkey)?> FindAsync(Guid userId, string passkeyId)
    {
        if (passkeyId.Length is 0 or > MaxIdLength) return null;

        byte[] credentialId;
        try
        {
            credentialId = Base64Url.DecodeFromChars(passkeyId);
        }
        catch (FormatException)
        {
            return null;
        }

        if (await users.FindByIdAsync(userId.ToString()) is not { } user) return null;
        return await users.GetPasskeyAsync(user, credentialId) is { } passkey ? (user, passkey) : null;
    }

    private async Task<ApplicationUser> RequireAsync(Guid userId) =>
        await users.FindByIdAsync(userId.ToString()) ?? throw new UnauthenticatedException();

    private static StoredPasskey ToStored(UserPasskeyInfo passkey) => new(
        Base64Url.EncodeToString(passkey.CredentialId),
        string.IsNullOrWhiteSpace(passkey.Name) ? PasskeyPolicy.DefaultName : passkey.Name,
        passkey.CreatedAt,
        passkey.IsBackedUp);

    private static void Ensure(IdentityResult result, Guid userId)
    {
        // Un fallo aquí es de concurrencia (otra petición ha cambiado la cuenta a la vez): mejor reintentar que dejarlo a medias.
        if (result.Succeeded) return;
        if (result.Errors.Any(e => e.Code == nameof(IdentityErrorDescriber.ConcurrencyFailure))) throw new ConcurrentChangeException();
        throw new InvalidOperationException($"No se han podido guardar las passkeys de la cuenta {userId}: {string.Join(", ", result.Errors.Select(e => e.Code))}");
    }
}
