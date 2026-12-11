using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Common;
using Atilen.Application.Privacy.Deletion;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Privacy;

namespace Atilen.Application.Auth;

// La sesión de una cuenta que ya ha demostrado quién es, con su contraseña o con una passkey: sesión renovable, token de
// acceso con la huella de la contraseña y la cuenta al día. Con la baja pedida no se entra: el frontal ofrece cancelarla
// (con el email y la contraseña).
internal sealed class AccountSignIn(
    IIdentityService identity,
    AccountStores stores,
    ITokenService tokens,
    IAuthSessions sessions,
    IAccountDeletionStore deletions)
{
    public async Task<AuthResponse> OpenAsync(Guid userId, string email, bool persistent, CancellationToken cancellationToken)
    {
        if (await deletions.GetPendingAsync(userId, cancellationToken) is { } pending)
            throw new ConflictException(ErrorCode.PrivacyDeletionPending, AccountDeletionEmails.Day(pending.DueAt));

        var (type, profileId) = await AccountResolver.IdentifyAsync(userId, stores.Players, stores.Coaches, stores.Clubs, cancellationToken);
        var stamp = await identity.GetSessionStampAsync(userId, cancellationToken);
        var session = await sessions.OpenAsync(userId, persistent, cancellationToken);
        var token = tokens.CreateToken(userId, email, type, profileId, stamp, session.SessionId);
        var account = await AccountResolver.ForUserAsync(userId, stores, cancellationToken);

        return new AuthResponse(token.AccessToken, token.ExpiresAt, account, session.Refresh);
    }
}
