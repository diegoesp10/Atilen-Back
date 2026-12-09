using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Common;
using Atilen.Domain.Clubs;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Licensing;

namespace Atilen.Application.Licensing;

// La licencia de la cuenta que hace la petición: la del club (solo clubes) o la individual (solo jugadores y
// entrenadores), y la comprobación de que un pago es de una de ellas.
internal sealed class LicenseAccounts(ICurrentUser currentUser, ILicenseGate gate, IClubStore clubs, ILicenseStore licenses)
{
    public async Task<(Club Club, AccountLicense License)> CurrentClubAsync(CancellationToken cancellationToken)
    {
        var club = await Resolvers.CurrentClubAsync(currentUser, clubs, cancellationToken);
        return (club, await gate.EnsureForClubAsync(club, cancellationToken));
    }

    public async Task<AccountLicense> CurrentIndividualAsync(CancellationToken cancellationToken)
    {
        if (!currentUser.IsAuthenticated) throw new UnauthenticatedException();
        if (currentUser.CoachId is { } coachId) return await gate.EnsureIndividualAsync(LicenseHolder.Coach, coachId, cancellationToken);
        if (currentUser.PlayerId is { } playerId) return await gate.EnsureIndividualAsync(LicenseHolder.Player, playerId, cancellationToken);
        throw new ForbiddenException(ErrorCode.LicenseIndividualOnly);
    }

    // Si ahora le cubre la licencia de un club (la de su equipo), la individual no le hace falta.
    public Task<bool> CoveredByClubAsync(CancellationToken cancellationToken) => gate.IsViewerLicensedAsync(currentUser, cancellationToken);

    // El pago y su licencia, solo si la licencia es de quien lo pide (si no, como si no existiera).
    public async Task<(LicensePayment Payment, AccountLicense License)> OwnPaymentAsync(string sessionId, CancellationToken cancellationToken)
    {
        if (!currentUser.IsAuthenticated) throw new UnauthenticatedException();
        var payment = await licenses.GetPaymentBySessionAsync(sessionId, cancellationToken);
        var license = payment is null ? null : await licenses.GetByIdAsync(payment.LicenseId, cancellationToken);
        if (payment is null || license is null || !IsOwn(license))
            throw new NotFoundException(ErrorCode.LicensePaymentNotFound, sessionId);
        return (payment, license);
    }

    private bool IsOwn(AccountLicense license) => license.Holder switch
    {
        LicenseHolder.Club => currentUser.ClubId is { } club && license.ClubId == club,
        LicenseHolder.Player => currentUser.PlayerId is { } player && license.PlayerId == player,
        LicenseHolder.Coach => currentUser.CoachId is { } coach && license.CoachId == coach,
        _ => false,
    };
}
