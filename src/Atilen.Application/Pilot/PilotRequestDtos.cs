using Atilen.Domain.Pilot;

namespace Atilen.Application.Pilot;

// Una solicitud para la administración. InvitationCode: el de la invitación creada desde ella, para copiar el enlace.
public sealed record PilotRequestDto(
    Guid Id,
    string ClubName,
    string ContactName,
    string? Role,
    string Email,
    string? Phone,
    string? Teams,
    string? Message,
    PilotRequestStatus Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset? HandledAt,
    Guid? InvitationId,
    string? InvitationCode);

internal static class PilotRequestMapper
{
    public static PilotRequestDto ToDto(PilotRequest request, string? invitationCode) => new(
        request.Id, request.ClubName, request.ContactName, request.Role, request.Email, request.Phone, request.Teams, request.Message,
        request.Status, request.CreatedAt, request.HandledAt, request.InvitationId, invitationCode);
}
