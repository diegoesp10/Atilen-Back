using Atilen.Application.Audit;
using Atilen.Application.Clubs.Appointments;
using Atilen.Application.Common;
using Atilen.Application.Licensing;
using Atilen.Application.Squads;
using Atilen.Domain.Audit;
using Atilen.Domain.Clubs;
using Atilen.Domain.Coaches;
using Atilen.Domain.Common.Errors;
using Atilen.Domain.Squads;
using Atilen.Domain.Teams;

namespace Atilen.Application.Coaches.Appointments;

internal sealed class AppointmentRedemption(
    ICoachAppointmentStore appointments,
    ISquadStore squads,
    ITeamStore teams,
    ILicenseGate licenses,
    IAuditLog audit,
    Squads.Injuries.InjuryCarryOver? carryOver = null)
{
    public async Task<CoachAppointment> FindRedeemableAsync(string accessCode, CancellationToken cancellationToken)
    {
        var appointment = await appointments.GetByAccessCodeAsync(AccessCodes.Normalize(accessCode), cancellationToken)
            ?? throw new NotFoundException(ErrorCode.AccessCodeNotFound, accessCode);

        if (appointment.IsRevoked)
            throw new ConflictException(ErrorCode.AppointmentRevoked);

        if (appointment.IsRedeemed)
            throw new ConflictException(ErrorCode.AppointmentAlreadyRedeemed);

        await licenses.EnsureTeamLicensedAsync(appointment.TeamId, cancellationToken);
        return appointment;
    }

    public async Task<Squad> RedeemAsync(CoachAppointment appointment, Coach coach, DateTimeOffset now, CancellationToken cancellationToken)
    {
        appointment.Redeem(coach.Id, now);

        var squad = await SquadOpening.OpenAsync(squads, teams, appointment.TeamId, appointment.SeasonId, now, cancellationToken, carryOver);
        squad.AddStaff(coach.Id, appointment.Role, now, appointment.ValidUntil, appointment.Id);

        // También se canjea al registrarse, aún sin sesión: el autor es el propio técnico.
        audit.Record(
            AuditAction.AppointmentRedeemed, new AuditActor(AuditActorKind.Coach, coach.UserId, coach.DisplayName),
            await AppointmentAuditText.DescribeAsync(appointment, teams, cancellationToken), appointment.ClubId, AppointmentAuditText.Detail(appointment));
        return squad;
    }
}
