using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Domain.Clubs;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Passes;
using Microsoft.Extensions.Options;

namespace Atilen.Application.Passes;

public sealed record StartPayoutOnboardingCommand : ICommand<PayoutOnboardingDto>;

// Con la pasarela simulada y Passes:SimulatedPayments apagado (Production hasta conectar Stripe Connect) no se abre ninguna
// cuenta de cobro: sin ella el club no puede poner precio a sus pases, así que nunca hay ventas ni saldos de mentira.
internal sealed class StartPayoutOnboardingHandler(
    ICurrentUser currentUser,
    IClubStore clubs,
    IClubPayoutAccountStore accounts,
    IClubPayoutProvider provider,
    IOptions<PassOptions> options,
    IUnitOfWork unitOfWork,
    TimeProvider clock) : ICommandHandler<StartPayoutOnboardingCommand, PayoutOnboardingDto>
{
    public async Task<PayoutOnboardingDto> Handle(StartPayoutOnboardingCommand command, CancellationToken cancellationToken)
    {
        var club = await Resolvers.CurrentClubAsync(currentUser, clubs, cancellationToken);
        if (provider.Simulated && !options.Value.SimulatedPayments)
            throw new ConflictException(ErrorCode.PayoutsUnavailable);

        var account = await accounts.GetByClubAsync(club.Id, cancellationToken);
        var link = await provider.StartOnboardingAsync(club.Id, account?.ProviderAccountId, PassLedger.ReturnPath, cancellationToken);

        var now = clock.GetUtcNow();
        if (account is null)
        {
            account = ClubPayoutAccount.Open(club.Id, provider.Name, link.AccountId, now);
            accounts.Add(account);
        }

        var state = await provider.GetAccountAsync(account.ProviderAccountId, cancellationToken);
        account.Update(state.Status, state.BankLast4, now);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return new PayoutOnboardingDto(link.Url);
    }
}
