using System.ComponentModel;
using Atilen.Application.Clubs;
using Atilen.Application.Clubs.Appointments;
using Atilen.Application.Clubs.Catalog;
using Atilen.Application.Clubs.ManageTeams;
using Atilen.Application.Clubs.Roster;
using Atilen.Application.Clubs.Social;
using Atilen.Application.Teams;
using Atilen.Domain.Players;
using Atilen.Application.Teams.ImportCrest;
using Atilen.Domain.Squads;

namespace Atilen.Repository.Clubs;

public interface IClubsRepository
{
    Task<IReadOnlyList<ClubCatalogDto>> GetCatalogAsync(string? search, CancellationToken cancellationToken = default);
    Task<ClubDto> GetMineAsync(CancellationToken cancellationToken = default);
    Task<ClubSocialLinksDto> SetSocialLinksAsync(ClubSocialLinksRequest request, CancellationToken cancellationToken = default);
    Task<ClubTeamsChangeDto> AddTeamAsync(Guid teamId, CancellationToken cancellationToken = default);
    Task<ClubTeamsChangeDto> RemoveTeamAsync(Guid teamId, CancellationToken cancellationToken = default);
    Task<ClubSquadDto> OpenSquadAsync(Guid teamId, OpenClubSquadRequest request, CancellationToken cancellationToken = default);
    Task<TeamCrestImportDto> UploadTeamCrestAsync(Guid teamId, CrestUpload file, CancellationToken cancellationToken = default);
    Task<TeamProfileDto> SetTeamPitchAsync(Guid teamId, TeamPitchRequest request, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<RosterEntryDto>> AddRosterEntryAsync(Guid teamId, RosterEntryRequest request, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<RosterEntryDto>> UpdateRosterEntryAsync(Guid teamId, Guid entryId, RosterEntryRequest request, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<RosterEntryDto>> RemoveRosterEntryAsync(Guid teamId, Guid entryId, CancellationToken cancellationToken = default);
    Task<RosterEntryDetailDto> GetRosterEntryAsync(Guid teamId, Guid entryId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<RosterEntryDto>> UploadRosterPhotoAsync(Guid teamId, Guid entryId, CrestUpload file, CancellationToken cancellationToken = default);
    Task<AppointmentDto> CreateAppointmentAsync(CreateAppointmentRequest request, CancellationToken cancellationToken = default);
    Task<AppointmentDto> UpdateAppointmentAsync(Guid appointmentId, UpdateAppointmentRequest request, CancellationToken cancellationToken = default);
    Task<AppointmentDto> RevokeAppointmentAsync(Guid appointmentId, CancellationToken cancellationToken = default);
}

public sealed record RosterEntryRequest(
    [property: Description("Nombre y apellidos.")]
    string FullName,
    [property: Description("Goalkeeper, Defender, Midfielder, Forward o vacío.")]
    Position? Position);

public sealed record OpenClubSquadRequest(
    [property: Description("Partido desde el que se abre: la plantilla es la de la temporada de ese partido. Vacío = la temporada que se está viendo.")]
    Guid? MatchId);

public sealed record TeamPitchRequest(
    [property: Description("Largo del terreno de juego en metros (60-130); null junto con el ancho para quitar las medidas.")]
    decimal? LengthM,
    [property: Description("Ancho en metros (35-90).")]
    decimal? WidthM);

public sealed record ClubSocialLinksRequest(
    [property: Description("La web propia del club (https://…); vacía para quitarla. Sin https:// se le pone; con http:// no vale.")]
    string? Website,
    [property: Description("El enlace del perfil de Instagram o solo el usuario («@usuario»); vacío para quitarlo.")]
    string? Instagram,
    [property: Description("El enlace del perfil de X (también twitter.com) o solo el usuario.")]
    string? X,
    [property: Description("El enlace de la página de Facebook (usuario, profile.php?id=… o groups/…) o solo el usuario.")]
    string? Facebook,
    [property: Description("El enlace del perfil de TikTok (tiktok.com/@usuario) o solo el usuario.")]
    string? TikTok,
    [property: Description("El enlace del canal de YouTube (@canal, channel/UC…, c/… o user/…) o solo el @canal.")]
    string? YouTube)
{
    internal SetClubSocialLinksCommand ToCommand() => new(Website, Instagram, X, Facebook, TikTok, YouTube);
}

public sealed record ClubTeamRequest(
    [property: Description("Id del equipo (GET /api/teams?competitionId=...).")]
    Guid TeamId);

public sealed record CreateAppointmentRequest(
    [property: Description("Equipo del club.")]
    Guid TeamId,
    [property: Description("Nombre del técnico.")]
    string CoachName,
    [property: Description("Email del técnico (opcional).")]
    string? Email,
    [property: Description("Rol: HeadCoach, AssistantCoach, Delegate, Physio, Analyst u Other.")]
    StaffRole Role,
    [property: Description("Último día de validez (yyyy-MM-dd). Vacío = hasta el final de la temporada.")]
    DateOnly? ValidUntil)
{
    internal CreateAppointmentCommand ToCommand() => new(TeamId, CoachName, Email, Role, ValidUntil);
}

public sealed record UpdateAppointmentRequest(
    [property: Description("Nuevo último día de validez (yyyy-MM-dd), sin pasar del final de la temporada.")]
    DateOnly ValidUntil);
