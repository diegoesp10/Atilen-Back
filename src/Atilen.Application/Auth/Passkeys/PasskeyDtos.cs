using System.ComponentModel;
using System.Text.Json;
using Atilen.Application.Abstractions.Identity;

namespace Atilen.Application.Auth.Passkeys;

public sealed record PasskeyOptionsDto(
    [property: Description("El reto pendiente: se devuelve tal cual al terminar. Caduca a los 5 minutos y vale una sola vez.")]
    string ChallengeId,
    [property: Description("Opciones de WebAuthn para navigator.credentials.create() (alta) o navigator.credentials.get() (entrar), con los datos binarios en base64url (PublicKeyCredential.parseCreationOptionsFromJSON / parseRequestOptionsFromJSON).")]
    JsonElement Options);

public sealed record PasskeyDto(
    [property: Description("Identificador de la passkey: el de su credencial, en base64url.")]
    string Id,
    [property: Description("Nombre con el que la reconoce su dueño («iPhone», «Portátil del club»).")]
    string Name,
    [property: Description("Cuándo se dio de alta.")]
    DateTimeOffset CreatedAt,
    [property: Description("Sincronizada en la nube de su dueño (llavero de iCloud, gestor de contraseñas de Google...): sirve también en sus otros dispositivos con esa cuenta.")]
    bool Synced);

internal static class PasskeyMapping
{
    public static PasskeyDto ToDto(this StoredPasskey passkey) => new(passkey.Id, passkey.Name, passkey.CreatedAt, passkey.Synced);

    public static PasskeyOptionsDto ToDto(this PasskeyCeremony ceremony)
    {
        using var options = JsonDocument.Parse(ceremony.OptionsJson);
        return new PasskeyOptionsDto(ceremony.ChallengeId, options.RootElement.Clone());
    }
}
