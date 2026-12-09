using Atilen.Domain.Squads;

namespace Atilen.Domain.Referees;

// Quién pone una nota: el club del equipo (su nombre) o un técnico de su plantilla (su nombre y su función en ella), y
// con qué cuenta. Se guarda tal cual estaba al votar.
public sealed record RefereeRater(Guid? ClubId, Guid? CoachId, Guid? UserId, string Name, StaffRole? StaffRole = null);
