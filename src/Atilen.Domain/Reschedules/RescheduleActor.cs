using Atilen.Domain.Squads;

namespace Atilen.Domain.Reschedules;

// Quien escribe en nombre de su equipo, tal como es en ese momento: la cuenta del club con su nombre o el técnico con su
// nombre y su función en la plantilla.
public sealed record RescheduleActor(Guid TeamId, Guid? ClubId, Guid? CoachId, Guid? UserId, string Name, StaffRole? StaffRole = null);
