using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Domain.Common.Errors;

namespace Atilen.Application.Licensing;

public sealed record ConfirmMyLicensePaymentCommand(string SessionId) : ICommand<IndividualLicenseDto>;

internal sealed class ConfirmMyLicensePaymentHandler(
    LicenseAccounts accounts,
    LicenseCheckoutCompletion completion,
    LicenseDescriber describer) : ICommandHandler<ConfirmMyLicensePaymentCommand, IndividualLicenseDto>
{
    public async Task<IndividualLicenseDto> Handle(ConfirmMyLicensePaymentCommand command, CancellationToken cancellationToken)
    {
        var (payment, license) = await accounts.OwnPaymentAsync(command.SessionId, cancellationToken);
        if (!license.IsIndividual) throw new NotFoundException(ErrorCode.LicensePaymentNotFound, command.SessionId);
        var completed = await completion.CompleteAsync(payment, cancellationToken);
        return await describer.DescribeIndividualAsync(completed, await accounts.CoveredByClubAsync(cancellationToken), cancellationToken);
    }
}
