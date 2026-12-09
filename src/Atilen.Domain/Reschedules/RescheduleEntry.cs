using Atilen.Domain.Common;
using Atilen.Domain.Squads;

namespace Atilen.Domain.Reschedules;

// Una línea de la conversación: una propuesta (con su fecha y hora), un mensaje, una decisión o lo que pasa solo (el envío
// a la federación, que el calendario la recoja, que caduque). Las que pasan solas no tienen equipo ni autor.
public sealed class RescheduleEntry : Entity
{
    public Guid RescheduleId { get; private set; }
    public int Sequence { get; private set; }
    public RescheduleEntryKind Kind { get; private set; }
    public Guid? TeamId { get; private set; }
    public Guid? ClubId { get; private set; }
    public Guid? CoachId { get; private set; }
    public Guid? UserId { get; private set; }
    public string? AuthorName { get; private set; }
    public StaffRole? AuthorStaffRole { get; private set; }
    public DateTimeOffset? KickoffAt { get; private set; }
    public string? Text { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    private RescheduleEntry() { }

    internal static RescheduleEntry Create(
        Guid rescheduleId, int sequence, RescheduleEntryKind kind, RescheduleActor? actor, DateTimeOffset? kickoffAt, string? text, DateTimeOffset now) =>
        new()
        {
            Id = NewId(),
            RescheduleId = rescheduleId,
            Sequence = sequence,
            Kind = kind,
            TeamId = actor?.TeamId,
            ClubId = actor?.ClubId,
            CoachId = actor?.CoachId,
            UserId = actor?.UserId,
            AuthorName = actor is null ? null : Guard.NotEmpty(actor.Name, "autor", MatchReschedule.MaxAuthorNameLength),
            AuthorStaffRole = actor?.CoachId is null ? null : actor.StaffRole,
            KickoffAt = kickoffAt,
            Text = string.IsNullOrWhiteSpace(text) ? null : Guard.NotEmpty(text, "texto", MatchReschedule.MaxTextLength),
            CreatedAt = now,
        };
}
