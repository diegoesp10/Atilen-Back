using System.ComponentModel;
using Atilen.Domain.Audit;

namespace Atilen.Application.Audit;

public sealed record AuditEntryDto(
    long Id,
    DateTimeOffset OccurredAt,
    AuditAction Action,
    string ActionLabel,
    AuditActorKind ActorKind,
    string ActorKindLabel,
    [property: Description("Club, técnico o jugador que lo hizo; «Administración» o «Atilen» (un trabajo programado, la pasarela de pago).")]
    string ActorName,
    Guid? ClubId,
    string? ClubName,
    string Summary,
    [property: Description("Lo técnico: en los cambios del administrador, el método, la ruta y sus valores.")]
    string? Detail);

public sealed record AuditActionOptionDto(AuditAction Value, string Label, string Group);

public sealed record AuditClubDto(Guid Id, string Name);

public sealed record AuditLogDto(
    IReadOnlyList<AuditEntryDto> Entries,
    [property: Description("Cuántas cumplen el filtro (las de esta página son como mucho pageSize).")]
    int Total,
    int Page,
    int PageSize,
    IReadOnlyList<AuditActionOptionDto> Actions,
    [property: Description("Los clubes que salen en el registro, para el filtro.")]
    IReadOnlyList<AuditClubDto> Clubs);

public sealed record AuditFilter(
    DateTimeOffset? From,
    DateTimeOffset? To,
    AuditAction? Action,
    AuditActorKind? ActorKind,
    Guid? ClubId,
    string? Search);

public sealed record AuditPage(IReadOnlyList<AuditEntry> Entries, int Total);

// Las búsquedas se hacen en SQL Server: el registro crece sin parar durante dos años y aquí solo llega una página.
public interface IAuditReports
{
    Task<AuditPage> SearchAsync(AuditFilter filter, int skip, int take, CancellationToken cancellationToken);

    Task<IReadOnlyList<Guid>> ClubIdsAsync(CancellationToken cancellationToken);
}
