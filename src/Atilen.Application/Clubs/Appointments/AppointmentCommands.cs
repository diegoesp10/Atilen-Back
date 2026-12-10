using System.ComponentModel;
using System.Globalization;
using Atilen.Application.Abstractions.Identity;
using Atilen.Application.Abstractions.Messaging;
using Atilen.Application.Audit;
using Atilen.Application.Auth;
using Atilen.Application.Common;
using Atilen.Application.Licensing;
using Atilen.Domain.Audit;
using Atilen.Domain.Clubs;
using Atilen.Domain.Common;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Squads;
using FluentValidation;

namespace Atilen.Application.Clubs.Appointments;

public sealed record CreateAppointmentCommand(
    [property: Description("Equipo del club.")]
    Guid TeamId,
    [property: Description("Nombre del técnico, tal y como lo conoce el club.")]
    string CoachName,
    [property: Description("Email del técnico (opcional, orientativo).")]
    string? Email,
    [property: Description("Rol: HeadCoach, AssistantCoach, Delegate, Physio, Analyst u Other.")]
    StaffRole Role,
    [property: Description("Último día de validez (yyyy-MM-dd). Vacío = hasta el final de la temporada.")]
    DateOnly? ValidUntil) : ICommand<AppointmentDto>;

internal sealed class CreateAppointmentValidator : AbstractValidator<CreateAppointmentCommand>
{
    public CreateAppointmentValidator()
    {
        RuleFor(x => x.TeamId).NotEmpty();
        RuleFor(x => x.CoachName).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Email).EmailAddress().MaximumLength(256).When(x => !string.IsNullOrWhiteSpace(x.Email));
        RuleFor(x => x.Role).IsInEnum();
    }
}

internal sealed class CreateAppointmentHandler(
    ICurrentUser currentUser,
    AccountStores stores,
    LicenseDescriber licenses,
    ILicensingCatalog licensing,
    IAuditLog audit,
    IUnitOfWork unitOfWork) : ICommandHandler<CreateAppointmentCommand, AppointmentDto>
{
    private static readonly CultureInfo Spanish = CultureInfo.GetCultureInfo("es-ES");

    public async Task<AppointmentDto> Handle(CreateAppointmentCommand command, CancellationToken cancellationToken)
    {
        var club = await Resolvers.CurrentClubAsync(currentUser, stores.Clubs, cancellationToken);

        if (!club.Manages(command.TeamId))
            throw new ForbiddenException(ErrorCode.ClubTeamNotLinked);

        await stores.Seasons.EnsureEditableAsync(cancellationToken);
        var (_, season) = await Resolvers.SeasonOfTeamAsync(stores.Competitions, stores.Seasons, command.TeamId, cancellationToken);
        var today = SquadAccess.Today(stores.Clock);
        var validUntil = command.ValidUntil ?? season.EndsOn;

        EnsureWithinSeason(validUntil, season.EndsOn);

        if (validUntil < today)
            throw new ConflictException(ErrorCode.AppointmentValidityPast);

        // Sin licencia vigente no se nombra a nadie; con ella, cada técnico ocupa una de las licencias de técnico del club,
        // una bolsa que se reparte entre todos sus equipos.
        var license = await stores.Licenses.EnsureForClubAsync(club, cancellationToken);
        if (!license.IsActiveOn(SquadAccess.Today(stores.Clock)))
            throw new ForbiddenException(ErrorCode.LicenseRequired);
        var limit = license.StaffLimit((await licensing.GetAsync(cancellationToken)).TrialStaffSeats);
        if (await licenses.ClubStaffCountAsync(club, cancellationToken) >= limit)
            throw new ConflictException(ErrorCode.LicenseStaffLimit, LicenseTexts.Staff(limit));

        var appointment = CoachAppointment.Create(
            club.Id, command.TeamId, season.Id, command.CoachName, command.Email, command.Role, today, validUntil, stores.Clock.GetUtcNow());

        stores.Appointments.Add(appointment);
        await audit.RecordAsync(
            AuditAction.AppointmentCreated, await AppointmentAuditText.DescribeAsync(appointment, stores.Teams, cancellationToken), club.Id,
            AppointmentAuditText.Detail(appointment), cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return await ClubMapper.ToDtoAsync(appointment, stores, today, cancellationToken);
    }

    // Un nombramiento no vale más allá del final de su temporada, tampoco al cambiarle la validez.
    internal static void EnsureWithinSeason(DateOnly validUntil, DateOnly seasonEndsOn)
    {
        if (validUntil > seasonEndsOn)
            throw new ConflictException(ErrorCode.AppointmentBeyondSeason, seasonEndsOn.ToString("dd/MM/yyyy", Spanish));
    }
}

public sealed record RevokeAppointmentCommand(Guid AppointmentId) : ICommand<AppointmentDto>;

internal sealed class RevokeAppointmentValidator : AbstractValidator<RevokeAppointmentCommand>
{
    public RevokeAppointmentValidator() => RuleFor(x => x.AppointmentId).NotEmpty();
}

internal sealed class RevokeAppointmentHandler(
    ICurrentUser currentUser,
    AccountStores stores,
    IAuditLog audit,
    IUnitOfWork unitOfWork) : ICommandHandler<RevokeAppointmentCommand, AppointmentDto>
{
    public async Task<AppointmentDto> Handle(RevokeAppointmentCommand command, CancellationToken cancellationToken)
    {
        var club = await Resolvers.CurrentClubAsync(currentUser, stores.Clubs, cancellationToken);
        var appointment = await AppointmentOfClubAsync(stores, club.Id, command.AppointmentId, cancellationToken);
        var now = stores.Clock.GetUtcNow();

        appointment.Revoke(now);

        if (appointment.CoachId is { } coachId
            && await stores.Squads.GetByTeamAndSeasonAsync(appointment.TeamId, appointment.SeasonId, cancellationToken) is { } squad
            && squad.Staff.Any(s => s.CoachId == coachId && s.IsActive))
        {
            squad.RemoveStaff(coachId, now);
        }

        await audit.RecordAsync(
            AuditAction.AppointmentEnded, await AppointmentAuditText.DescribeAsync(appointment, stores.Teams, cancellationToken), club.Id,
            AppointmentAuditText.Detail(appointment), cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return await ClubMapper.ToDtoAsync(appointment, stores, SquadAccess.Today(stores.Clock), cancellationToken);
    }

    internal static async Task<CoachAppointment> AppointmentOfClubAsync(AccountStores stores, Guid clubId, Guid appointmentId, CancellationToken cancellationToken)
    {
        var appointment = await stores.Appointments.GetByIdAsync(appointmentId, cancellationToken)
            ?? throw new NotFoundException(ErrorCode.AppointmentNotFound, appointmentId);

        if (appointment.ClubId != clubId)
            throw new ForbiddenException(ErrorCode.AppointmentNotOfClub);

        return appointment;
    }
}

public sealed record UpdateAppointmentCommand(
    Guid AppointmentId,
    [property: Description("Nuevo último día de validez (yyyy-MM-dd).")]
    DateOnly ValidUntil) : ICommand<AppointmentDto>;

internal sealed class UpdateAppointmentValidator : AbstractValidator<UpdateAppointmentCommand>
{
    public UpdateAppointmentValidator() => RuleFor(x => x.AppointmentId).NotEmpty();
}

internal sealed class UpdateAppointmentHandler(
    ICurrentUser currentUser,
    AccountStores stores,
    IAuditLog audit,
    IUnitOfWork unitOfWork) : ICommandHandler<UpdateAppointmentCommand, AppointmentDto>
{
    public async Task<AppointmentDto> Handle(UpdateAppointmentCommand command, CancellationToken cancellationToken)
    {
        var club = await Resolvers.CurrentClubAsync(currentUser, stores.Clubs, cancellationToken);
        var appointment = await RevokeAppointmentHandler.AppointmentOfClubAsync(stores, club.Id, command.AppointmentId, cancellationToken);
        await stores.Licenses.EnsureTeamLicensedAsync(appointment.TeamId, cancellationToken);
        var (_, season) = await Resolvers.SeasonByIdAsync(stores.Competitions, appointment.SeasonId, cancellationToken);

        CreateAppointmentHandler.EnsureWithinSeason(command.ValidUntil, season.EndsOn);

        appointment.SetValidity(command.ValidUntil);

        if (appointment.CoachId is { } coachId
            && await stores.Squads.GetByTeamAndSeasonAsync(appointment.TeamId, appointment.SeasonId, cancellationToken) is { } squad
            && squad.Staff.Any(s => s.CoachId == coachId && s.IsActive))
        {
            squad.SetStaffValidity(coachId, command.ValidUntil);
        }

        await audit.RecordAsync(
            AuditAction.AppointmentChanged, await AppointmentAuditText.DescribeAsync(appointment, stores.Teams, cancellationToken), club.Id,
            AppointmentAuditText.Detail(appointment), cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return await ClubMapper.ToDtoAsync(appointment, stores, SquadAccess.Today(stores.Clock), cancellationToken);
    }
}
