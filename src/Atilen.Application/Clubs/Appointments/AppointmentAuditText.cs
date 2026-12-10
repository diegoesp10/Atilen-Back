using Atilen.Domain.Clubs;
using Atilen.Domain.Teams;

namespace Atilen.Application.Clubs.Appointments;

// Cómo sale un nombramiento en el registro de actividad: «Ana López, entrenador del Alevín A, hasta el 30/06/2027».
internal static class AppointmentAuditText
{
    public static async Task<string> DescribeAsync(CoachAppointment appointment, ITeamStore teams, CancellationToken cancellationToken)
    {
        var team = (await teams.GetByIdAsync(appointment.TeamId, cancellationToken))?.Name ?? "un equipo";
        var role = Reschedules.RescheduleEmails.RoleLabel(appointment.Role).ToLowerInvariant();
        return $"{appointment.CoachName}, {role} del {team}, hasta el {appointment.ValidUntil:dd/MM/yyyy}";
    }

    public static string Detail(CoachAppointment appointment) => $"Nombramiento {appointment.Id}, equipo {appointment.TeamId}";
}
