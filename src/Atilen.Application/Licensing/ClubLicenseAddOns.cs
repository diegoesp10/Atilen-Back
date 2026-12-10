using System.ComponentModel;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Audit;
using Atilen.Application.Common;
using Atilen.Application.Videos;
using Atilen.Domain.Audit;
using Atilen.Domain.Clubs;
using Atilen.Domain.Common;
using Atilen.Domain.Licensing;
using FluentValidation;

namespace Atilen.Application.Licensing;

public sealed record ClubLicenseChangeDto(
    ClubLicenseDto License,
    [property: Description("Lo que se ha cobrado al momento con el método de pago guardado: la parte de lo añadido que queda hasta la renovación. 0 si no se ha añadido nada o si aún dura la prueba (entra en el primer cobro).")]
    int ChargedNowCents);

// Lo que paga aparte la licencia de un club (técnicos, equipos y ampliaciones de espacio): cambia la cantidad en la
// licencia y en la pasarela y devuelve lo que se cobra al momento. Lo añadido con un periodo pagado se cobra ya, la parte
// que queda hasta la renovación, con el método de pago guardado en la pasarela (la simulada lo da por cobrado); en la
// prueba entra en el primer cobro. Lo quitado deja de pagarse en la renovación.
internal sealed class ClubLicenseBilling(ILicensePaymentGateway gateway, ILicensingCatalog catalog, TimeProvider clock)
{
    public async Task<int> ChangeAsync(AccountLicense license, LicenseItem item, int quantity, CancellationToken cancellationToken)
    {
        var today = SquadAccess.Today(clock);
        var now = clock.GetUtcNow();
        var renewalBefore = license.RenewalAddOns.Quantity(item);
        var added = item switch
        {
            LicenseItem.StaffSeat => license.ChangeStaffSeats(quantity, today, now),
            LicenseItem.Team => license.ChangeTeams(quantity, today, now),
            LicenseItem.StoragePack => license.ChangeStoragePacks(quantity, today, now),
            _ => throw new ArgumentOutOfRangeException(nameof(item), item, "No se cobra por cantidad."),
        };
        if (license.Interval is not { } interval || !license.IsRenewing || !license.IsActiveOn(today)) return 0;

        var settings = await catalog.GetAsync(cancellationToken);
        var chargeNow = license.ProrationCents(added, settings.PriceCents(item, interval), today);
        var renewal = license.RenewalAddOns.Quantity(item);
        if (license.SubscriptionRef is { } subscription && (added > 0 || renewal != renewalBefore))
            await gateway.ChangeAddOnAsync(new AddOnChange(license.Id, subscription, item, renewal, chargeNow, license.ValidUntil), cancellationToken);
        return chargeNow;
    }

    // Tras vincular o quitar un equipo: la licencia paga los equipos de más del club (el primero va con ella) y, al quitar
    // uno, sus ampliaciones de espacio dejan de pagarse en la renovación.
    // «, 1,25 € cobrados ahora», para el registro de actividad; nada si no se ha cobrado.
    public async Task<string> ChargedNowTextAsync(int cents, CancellationToken cancellationToken) =>
        cents > 0 ? LicenseTexts.ChargedNow(cents, (await catalog.GetAsync(cancellationToken)).Currency) : "";

    public async Task<int> SyncClubTeamsAsync(Club club, AccountLicense license, CancellationToken cancellationToken)
    {
        var charged = await ChangeAsync(license, LicenseItem.Team, club.BilledTeams, cancellationToken);
        if (license.IsRenewing && license.IsActiveOn(SquadAccess.Today(clock)) && club.StoragePacks != license.RenewalStoragePacks)
            charged += await ChangeAsync(license, LicenseItem.StoragePack, club.StoragePacks, cancellationToken);
        return charged;
    }
}

public sealed record ChangeStaffSeatsCommand(
    [property: Description("Licencias de técnico que quiere tener el club.")]
    int StaffSeats) : ICommand<ClubLicenseChangeDto>;

internal sealed class ChangeStaffSeatsValidator : AbstractValidator<ChangeStaffSeatsCommand>
{
    public ChangeStaffSeatsValidator() => RuleFor(x => x.StaffSeats).GreaterThanOrEqualTo(0).WithName("Técnicos");
}

// Licencias de técnico del club, una vez contratada la de club: las que se quitan, nunca por debajo de los nombramientos
// que ya hay.
internal sealed class ChangeStaffSeatsHandler(
    LicenseAccounts accounts,
    ClubLicenseBilling billing,
    LicenseDescriber describer,
    ILicensingCatalog catalog,
    IAuditLog audit,
    IUnitOfWork unitOfWork) : ICommandHandler<ChangeStaffSeatsCommand, ClubLicenseChangeDto>
{
    public async Task<ClubLicenseChangeDto> Handle(ChangeStaffSeatsCommand command, CancellationToken cancellationToken)
    {
        var (club, license) = await accounts.CurrentClubAsync(cancellationToken);
        var settings = await catalog.GetAsync(cancellationToken);
        settings.EnsureStaffSeatsAllowed(command.StaffSeats);
        if (command.StaffSeats < license.StaffSeats)
            await describer.EnsureStaffFitsAsync(club, command.StaffSeats, cancellationToken);

        var before = license.StaffSeats;
        var charged = await billing.ChangeAsync(license, LicenseItem.StaffSeat, command.StaffSeats, cancellationToken);
        await audit.RecordAsync(
            AuditAction.LicenseAddOnsChanged,
            $"Licencias de técnico: de {before} a {command.StaffSeats}{LicenseTexts.ChargedNow(charged, settings.Currency)}",
            club.Id, $"Licencia {license.Id}", cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return new ClubLicenseChangeDto(await describer.DescribeAsync(license, cancellationToken), charged);
    }
}

public sealed record ChangeTeamStoragePacksCommand(
    Guid TeamId,
    [property: Description("Ampliaciones del espacio de vídeo que quiere tener ese equipo (0 = solo lo que incluye cada equipo).")]
    int StoragePacks) : ICommand<ClubLicenseChangeDto>;

internal sealed class ChangeTeamStoragePacksValidator : AbstractValidator<ChangeTeamStoragePacksCommand>
{
    public ChangeTeamStoragePacksValidator()
    {
        RuleFor(x => x.TeamId).NotEmpty();
        RuleFor(x => x.StoragePacks).GreaterThanOrEqualTo(0).WithName("Ampliaciones de espacio");
    }
}

// Espacio de vídeo de un equipo del club: el club decide sus ampliaciones, una vez contratada la licencia. Las que se quitan
// bajan su espacio ya y nunca por debajo de lo que ocupan sus vídeos.
internal sealed class ChangeTeamStoragePacksHandler(
    LicenseAccounts accounts,
    ClubLicenseBilling billing,
    LicenseDescriber describer,
    ClubVideoSpace videoSpace,
    VideoStorageAlerts storageAlerts,
    ILicensingCatalog catalog,
    IAuditLog audit,
    IUnitOfWork unitOfWork) : ICommandHandler<ChangeTeamStoragePacksCommand, ClubLicenseChangeDto>
{
    public async Task<ClubLicenseChangeDto> Handle(ChangeTeamStoragePacksCommand command, CancellationToken cancellationToken)
    {
        var (club, license) = await accounts.CurrentClubAsync(cancellationToken);
        var settings = await catalog.GetAsync(cancellationToken);
        settings.EnsureStoragePacksAllowed(command.StoragePacks);
        if (command.StoragePacks < club.Team(command.TeamId).StoragePacks)
            await videoSpace.EnsureTeamFitsAsync(club, license, settings, command.TeamId, command.StoragePacks, cancellationToken);

        var before = club.Team(command.TeamId).StoragePacks;
        club.SetTeamStoragePacks(command.TeamId, command.StoragePacks);
        var charged = await billing.ChangeAsync(license, LicenseItem.StoragePack, club.StoragePacks, cancellationToken);
        await audit.RecordAsync(
            AuditAction.LicenseAddOnsChanged,
            $"Espacio de vídeo de un equipo: de {LicenseTexts.StoragePacks(before)} a {LicenseTexts.StoragePacks(command.StoragePacks)}{LicenseTexts.ChargedNow(charged, settings.Currency)}",
            club.Id, $"Licencia {license.Id}, equipo {command.TeamId}", cancellationToken);
        // Con otro espacio, los avisos de poco espacio del equipo se recalculan: al ampliar se resuelven y al reducir pueden volver.
        await storageAlerts.SyncAsync(club, await videoSpace.DescribeTeamAsync(club, license, command.TeamId, cancellationToken), cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return new ClubLicenseChangeDto(await describer.DescribeAsync(license, cancellationToken), charged);
    }
}
