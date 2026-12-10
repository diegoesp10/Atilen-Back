using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Abstractions.Videos;
using Atilen.Application.Audit;
using Atilen.Application.Common;
using Atilen.Application.Licensing;
using Atilen.Domain.Alerts;
using Atilen.Domain.Audit;
using Atilen.Domain.Clubs;
using Atilen.Domain.Coaches;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Licensing;
using Atilen.Domain.Matches;
using Atilen.Domain.Passes;
using Atilen.Domain.Players;
using Atilen.Domain.Squads;
using Atilen.Domain.Teams;
using FluentValidation;
using Microsoft.Extensions.Options;

namespace Atilen.Application.Passes;

public sealed record RedeemPassCommand(string Code) : ICommand<MyPassDto>;

internal sealed class RedeemPassValidator : AbstractValidator<RedeemPassCommand>
{
    public RedeemPassValidator() => RuleFor(x => x.Code).NotEmpty().MaximumLength(30);
}

// Canjear: el pase se reserva primero (la versión de la fila impide que dos personas se lo queden a la vez), luego se
// cobra si tiene precio y, si el cobro no sale, vuelve a quedar libre.
internal sealed class RedeemPassHandler(
    ICurrentUser currentUser,
    IMatchPassStore passes,
    IPassSaleStore sales,
    IPassTransactionStore transactions,
    IClubPayoutAccountStore accounts,
    ISquadStore squads,
    IClubStore clubs,
    ICoachStore coaches,
    IPlayerStore players,
    IMatchStore matches,
    ITeamStore teams,
    ILicenseGate licenses,
    IPaymentGateway payments,
    IAlertStore alerts,
    IAuditLog audit,
    IOptions<PassOptions> options,
    IUnitOfWork unitOfWork,
    TimeProvider clock) : ICommandHandler<RedeemPassCommand, MyPassDto>
{
    public async Task<MyPassDto> Handle(RedeemPassCommand command, CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not { } userId) throw new UnauthenticatedException();

        var pass = await passes.GetByCodeAsync(command.Code, cancellationToken)
            ?? throw new NotFoundException(ErrorCode.PassNotFound);
        var squad = await squads.GetByIdAsync(pass.SquadId, cancellationToken)
            ?? throw new NotFoundException(ErrorCode.SquadNotFound, pass.SquadId);

        if (await SquadAccess.IsInsiderAsync(squad, currentUser, clock, clubs, cancellationToken))
            throw new ConflictException(ErrorCode.PassOwnTeam);

        if (await licenses.StatusForTeamAsync(pass.TeamId, cancellationToken) == LicenseStatus.Expired)
            throw new ForbiddenException(ErrorCode.LicenseRequired);

        var match = await matches.GetByIdAsync(pass.MatchId, cancellationToken)
            ?? throw new NotFoundException(ErrorCode.MatchNotFound, pass.MatchId);
        var teamMap = await PassContext.TeamsOfAsync([match], teams, cancellationToken);

        var now = clock.GetUtcNow();
        pass.Redeem(userId, await PassContext.AccountNameAsync(currentUser, clubs, coaches, players, cancellationToken), now);

        // Primero los motivos del propio pase (retirado, caducado, de otra persona...); luego, si tiene precio, que el club
        // pueda cobrarlo: uno puesto antes de que su cuenta de cobro dejara de estar activa no se vende sin ella.
        if (!pass.IsFree && !await PassSelling.CanChargeAsync(pass.ClubId, accounts, cancellationToken))
        {
            pass.ReleaseRedemption();
            throw new ConflictException(ErrorCode.PassClubCannotCharge);
        }

        // El aviso de «te han mandado un pase» se cierra con el canje: si es de pago, solo cuando el cobro sale.
        if (pass.IsFree) await PassSentAlerts.ResolveAsync(pass, alerts, now, cancellationToken);
        await audit.RecordAsync(AuditAction.PassRedeemed, await PassAuditText.DescribeAsync(pass, match, teams, cancellationToken), pass.ClubId, PassAuditText.Detail(pass), cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        if (!pass.IsFree)
            await ChargeAsync(pass, userId, match, teamMap, now, cancellationToken);

        return PassContext.ToMine(pass, new Dictionary<Guid, Match> { [match.Id] = match }, teamMap);
    }

    private async Task ChargeAsync(MatchPass pass, Guid userId, Match match, IReadOnlyDictionary<Guid, Team> teamMap, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var contents = pass.IncludesSheet && pass.IncludesVideo ? "acta interna y vídeo" : pass.IncludesSheet ? "acta interna" : "vídeo";
        var description = $"Pase del {teamMap.GetValueOrDefault(match.HomeTeamId)?.Name} - {teamMap.GetValueOrDefault(match.AwayTeamId)?.Name} ({contents})";

        PaymentResult payment;
        try
        {
            payment = await payments.ChargeAsync(new PaymentRequest(userId, pass.PriceCents, pass.Currency, description), cancellationToken);
        }
        catch
        {
            await ReleaseAsync(pass);
            throw;
        }

        if (!payment.Succeeded)
        {
            await ReleaseAsync(pass);
            throw payment.Error is { } reason
                ? new ConflictException(ErrorCode.PassPaymentRejected, reason)
                : new ConflictException(ErrorCode.PassPaymentFailed);
        }

        // La venta y su movimiento en el libro se guardan juntos: la parte del club pasa a su saldo en ese momento.
        var sale = PassSale.Record(pass, userId, options.Value.ClubSharePercent, payments.ProviderName, payment.Reference, now);
        var clubName = (await clubs.GetByIdAsync(pass.ClubId, CancellationToken.None))?.Name ?? "Club";
        sales.Add(sale);
        transactions.Add(PassTransaction.ForSale(sale, pass, clubName, PassLedger.SaleDescription(pass, match, teamMap), pass.RedeemedByName));
        await PassSentAlerts.ResolveAsync(pass, alerts, now, CancellationToken.None);
        await unitOfWork.SaveChangesAsync(CancellationToken.None);
    }

    private async Task ReleaseAsync(MatchPass pass)
    {
        pass.ReleaseRedemption();
        await unitOfWork.SaveChangesAsync(CancellationToken.None);
    }
}
