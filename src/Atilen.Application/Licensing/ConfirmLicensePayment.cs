using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Licensing;

namespace Atilen.Application.Licensing;

public sealed record ConfirmLicensePaymentCommand(string SessionId) : ICommand<ClubLicenseDto>;

internal sealed class ConfirmLicensePaymentHandler(
    LicenseAccounts accounts,
    LicenseCheckoutCompletion completion,
    LicenseDescriber describer) : ICommandHandler<ConfirmLicensePaymentCommand, ClubLicenseDto>
{
    public async Task<ClubLicenseDto> Handle(ConfirmLicensePaymentCommand command, CancellationToken cancellationToken)
    {
        var (payment, license) = await accounts.OwnPaymentAsync(command.SessionId, cancellationToken);
        if (license.Holder != LicenseHolder.Club) throw new NotFoundException(ErrorCode.LicensePaymentNotFound, command.SessionId);
        return await describer.DescribeAsync(await completion.CompleteAsync(payment, cancellationToken), cancellationToken);
    }
}
