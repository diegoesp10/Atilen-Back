using System.Security.Cryptography;
using Atilen.Application.Auth.Passkeys;
using Microsoft.Extensions.Caching.Memory;

namespace Atilen.Infrastructure.Identity;

// Los retos de WebAuthn pendientes, en el servidor: el estado que da el PasskeyHandler de Identity va sin firmar, así que
// nunca sale al navegador; a este solo le llega un identificador al azar. Cada reto caduca con PasskeyPolicy.ChallengeLifetime,
// sirve para una sola cosa (alta o entrar) y se gasta al leerlo, salga bien o mal. El alta queda además atada a su cuenta.
// En memoria, como los tickets de los vídeos: con más de una instancia de la API haría falta una caché compartida.
internal sealed class PasskeyChallenges(IMemoryCache cache)
{
    public enum Purpose
    {
        Registration,
        SignIn,
    }

    private sealed record Pending(Purpose Purpose, Guid? UserId, string State);

    private readonly Lock _gate = new();

    public string Issue(Purpose purpose, Guid? userId, string state)
    {
        var id = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(24));
        cache.Set(Key(id), new Pending(purpose, userId, state), PasskeyPolicy.ChallengeLifetime);
        return id;
    }

    // El estado del reto si es de ese tipo (y, en el alta, de esa cuenta); null si no existe, ha caducado o ya se usó.
    public string? Take(Purpose purpose, Guid? userId, string id)
    {
        if (id.Length is < 16 or > PasskeyPolicy.ChallengeIdMaxLength) return null;

        // Leer y gastar a la vez: dos peticiones con el mismo reto no pueden pasar las dos.
        Pending? pending;
        lock (_gate)
        {
            if (!cache.TryGetValue(Key(id), out pending) || pending is null) return null;
            cache.Remove(Key(id));
        }

        return pending.Purpose == purpose && pending.UserId == userId ? pending.State : null;
    }

    private static string Key(string id) => $"passkey-challenge:{id}";
}
