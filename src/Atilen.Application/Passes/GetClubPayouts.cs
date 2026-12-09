using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Domain.Clubs;
using Atilen.Domain.Common;
using Atilen.Domain.Passes;
using Microsoft.Extensions.Options;

namespace Atilen.Application.Passes;

public sealed record GetClubPayoutsQuery : IQuery<ClubPayoutsDto>;

internal sealed class GetClubPayoutsHandler(
    ICurrentUser currentUser,
    IClubStore clubs,
    IClubPayoutAccountStore accounts,
    IClubPayoutStore payouts,
    IPassTransactionStore transactions,
    IClubPayoutProvider provider,
    IOptions<PassOptions> options,
    IUnitOfWork unitOfWork,
    TimeProvider clock) : IQueryHandler<GetClubPayoutsQuery, ClubPayoutsDto>
{
    public async Task<ClubPayoutsDto> Handle(GetClubPayoutsQuery query, CancellationToken cancellationToken)
    {
        var club = await Resolvers.CurrentClubAsync(currentUser, clubs, cancellationToken);

        // Al volver del alta en la pasarela la cuenta puede seguir «en revisión»: se le pregunta cómo va.
        if (await accounts.GetByClubAsync(club.Id, cancellationToken) is { CanReceivePayouts: false } account)
        {
            var state = await provider.GetAccountAsync(account.ProviderAccountId, cancellationToken);
            if (account.Update(state.Status, state.BankLast4, clock.GetUtcNow()))
                await unitOfWork.SaveChangesAsync(cancellationToken);
        }

        return await ClubPayoutsView.BuildAsync(club, accounts, payouts, transactions, provider, options.Value, cancellationToken);
    }
}
