namespace Atilen.Application.Abstractions.Identity;

// Lo que el navegador necesita para crear una passkey o entrar con ella (las opciones de WebAuthn, en JSON) y el reto que
// las acompaña, guardado en el servidor: caduca a los pocos minutos y vale una sola vez.
public sealed record PasskeyCeremony(string ChallengeId, string OptionsJson);

// Una passkey de la cuenta. Id: el identificador de la credencial en base64url. Synced: está en la nube de su dueño (el
// llavero de iCloud, el gestor de contraseñas de Google...) y sirve también en sus otros dispositivos.
public sealed record StoredPasskey(string Id, string Name, DateTimeOffset CreatedAt, bool Synced);

// Entrar con huella, cara o el PIN del dispositivo (WebAuthn). La comprobación biométrica la hace el dispositivo: aquí solo
// se guarda la clave pública de cada passkey y se comprueba su firma. Nada de esto sirve para el administrador.
public interface IPasskeys
{
    Task<int> CountAsync(Guid userId, CancellationToken cancellationToken);

    Task<PasskeyCeremony> BeginRegistrationAsync(Guid userId, string email, string displayName, CancellationToken cancellationToken);

    // Comprueba lo que devuelve el navegador contra el reto de esa cuenta y guarda la passkey. ConflictException:
    // auth.passkey_expired si el reto ya no vale; auth.passkey_rejected si la respuesta no se puede comprobar.
    Task<StoredPasskey> CompleteRegistrationAsync(Guid userId, string challengeId, string credentialJson, string name, CancellationToken cancellationToken);

    // Sin cuenta: el navegador ofrece las passkeys que tenga guardadas para esta web.
    Task<PasskeyCeremony> BeginSignInAsync(CancellationToken cancellationToken);

    // La cuenta de la passkey si la firma vale (y su contador queda al día); null si no. ConflictException
    // auth.passkey_expired si el reto ya no vale.
    Task<Guid?> CompleteSignInAsync(string challengeId, string credentialJson, CancellationToken cancellationToken);

    Task<IReadOnlyList<StoredPasskey>> ListAsync(Guid userId, CancellationToken cancellationToken);

    // null si la cuenta no tiene esa passkey.
    Task<StoredPasskey?> RenameAsync(Guid userId, string passkeyId, string name, CancellationToken cancellationToken);

    // La que se ha quitado; null si la cuenta no la tenía.
    Task<StoredPasskey?> RemoveAsync(Guid userId, string passkeyId, CancellationToken cancellationToken);
}
