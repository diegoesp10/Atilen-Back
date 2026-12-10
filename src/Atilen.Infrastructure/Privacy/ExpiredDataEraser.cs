using Atilen.Application.Privacy.Retention;
using Atilen.Domain.Attendance;
using Atilen.Domain.Privacy;
using Atilen.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Atilen.Infrastructure.Privacy;

internal sealed class ExpiredDataEraser(AppDbContext db) : IExpiredDataEraser
{
    // La taquilla (con las entradas apuntadas en directo y sus móviles) y los partidos que añadió el club se van con él; los
    // nombramientos, cuando ya no los usa ningún cuerpo técnico (los de las plantillas que aún no se han borrado, o que ha
    // reclamado el club al volver, se quedan).
    public Task<int> EraseClosedClubsAsync(DateTimeOffset closedBefore, CancellationToken cancellationToken) =>
        InTransactionAsync(async () =>
        {
            var clubs = db.Clubs.Where(c => c.ClosedAt != null && c.ClosedAt < closedBefore).Select(c => c.Id);
            var erased = await db.Set<MatchAttendance>().Where(a => clubs.Contains(a.ClubId)).ExecuteDeleteAsync(cancellationToken);
            erased += await db.Set<OwnMatch>().Where(m => clubs.Contains(m.ClubId)).ExecuteDeleteAsync(cancellationToken);
            erased += await db.CoachAppointments
                .Where(a => clubs.Contains(a.ClubId) && !db.SquadStaff.Any(s => s.AppointmentId == a.Id))
                .ExecuteDeleteAsync(cancellationToken);
            return erased;
        }, cancellationToken);

    public Task<int> ErasePaymentsAsync(DateTimeOffset before, CancellationToken cancellationToken) =>
        InTransactionAsync(async () =>
            await EraseClosedClubsMoneyAsync(before, cancellationToken)
            + await EraseDeletedHoldersLicensesAsync(before, cancellationToken)
            + await EraseDeletedBuyersAsync(before, cancellationToken),
            cancellationToken);

    // De un club cerrado, todo su saldo: ventas, cobros, la cuenta de cobro y los movimientos. Desde que se cierra no se
    // mueve nada (antes tiene que cobrar lo suyo), así que el plazo cuenta desde el cierre, su último apunte.
    private async Task<int> EraseClosedClubsMoneyAsync(DateTimeOffset before, CancellationToken cancellationToken)
    {
        var clubs = db.Clubs.Where(c => c.ClosedAt != null && c.ClosedAt < before).Select(c => c.Id);
        var erased = await db.PassTransactions.Where(t => clubs.Contains(t.ClubId)).ExecuteDeleteAsync(cancellationToken);
        erased += await db.PassSales.Where(s => clubs.Contains(s.ClubId)).ExecuteDeleteAsync(cancellationToken);
        erased += await db.ClubPayouts.Where(p => clubs.Contains(p.ClubId)).ExecuteDeleteAsync(cancellationToken);
        erased += await db.ClubPayoutAccounts.Where(a => clubs.Contains(a.ClubId)).ExecuteDeleteAsync(cancellationToken);
        return erased;
    }

    // La licencia de un club cerrado o de una cuenta borrada, con sus pagos (en cascada): el último pago es, como tarde, de
    // antes de la baja, así que el plazo cuenta desde ella.
    private Task<int> EraseDeletedHoldersLicensesAsync(DateTimeOffset before, CancellationToken cancellationToken)
    {
        var clubs = db.Clubs.Where(c => c.ClosedAt != null && c.ClosedAt < before).Select(c => c.Id);
        var players = db.Players.Where(p => p.DeletedAt != null && p.DeletedAt < before).Select(p => p.Id);
        var coaches = db.Coaches.Where(c => c.DeletedAt != null && c.DeletedAt < before).Select(c => c.Id);
        return db.AccountLicenses
            .Where(l => (l.ClubId != null && clubs.Contains(l.ClubId.Value))
                || (l.PlayerId != null && players.Contains(l.PlayerId.Value))
                || (l.CoachId != null && coaches.Contains(l.CoachId.Value)))
            .ExecuteDeleteAsync(cancellationToken);
    }

    // Lo que compró una cuenta ya borrada en un club que sigue: la compra se borra; el movimiento del saldo del club y el
    // pase se quedan (el saldo es la suma de los movimientos, y el pase sigue canjeado), con «Cuenta borrada» en lugar de
    // su nombre. Cuenta desde cada compra.
    private async Task<int> EraseDeletedBuyersAsync(DateTimeOffset before, CancellationToken cancellationToken)
    {
        var users = db.Users.Select(u => u.Id);
        const string erasedName = AccountDeletion.ErasedAccountName;

        var erased = await db.PassSales.Where(s => s.PaidAt < before && !users.Contains(s.BuyerUserId)).ExecuteDeleteAsync(cancellationToken);
        erased += await db.PassTransactions
            .Where(t => t.OccurredAt < before && t.ActorUserId != null && !users.Contains(t.ActorUserId.Value))
            .ExecuteUpdateAsync(set => set.SetProperty(t => t.ActorUserId, (Guid?)null).SetProperty(t => t.ActorName, erasedName), cancellationToken);
        // De quién lo canjeó o para quién era solo se borra el nombre: el pase sigue contando como canjeado, o reservado.
        erased += await db.MatchPasses
            .Where(p => p.RedeemedAt < before && p.RedeemedByUserId != null && p.RedeemedByName != erasedName && !users.Contains(p.RedeemedByUserId.Value))
            .ExecuteUpdateAsync(set => set.SetProperty(p => p.RedeemedByName, erasedName), cancellationToken);
        erased += await db.MatchPasses
            .Where(p => p.CreatedAt < before && p.ForUserId != null && p.ForUserName != null && p.ForUserName != erasedName && !users.Contains(p.ForUserId.Value))
            .ExecuteUpdateAsync(set => set.SetProperty(p => p.ForUserName, erasedName), cancellationToken);
        return erased;
    }

    // La base reintenta los fallos pasajeros (EnableRetryOnFailure): con una transacción propia, todo el bloque.
    private Task<int> InTransactionAsync(Func<Task<int>> erase, CancellationToken cancellationToken) =>
        db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            var erased = await erase();
            await transaction.CommitAsync(cancellationToken);
            return erased;
        });
}
