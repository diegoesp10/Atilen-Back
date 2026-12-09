using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Atilen.Infrastructure.OfficialSheets.Asturfutbol;

internal sealed class FederationHttpCache
{
    public string Key { get; set; } = "";
    public string Url { get; set; } = "";
    public byte[]? Content { get; set; }
    public string? ContentType { get; set; }
    public int? StatusCode { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    // Cuándo se descargó la copia guardada: hay páginas que se quieren más frescas que la caducidad general.
    public DateTimeOffset? FetchedAt { get; set; }
    public DateTimeOffset? NextAttemptAt { get; set; }
    public Guid? LeaseId { get; set; }
    public DateTimeOffset? LeaseUntil { get; set; }
}

internal sealed class FederationRequestState
{
    public string Id { get; set; } = "asturfutbol";
    public DateTimeOffset NextRequestAt { get; set; }
    public DateTimeOffset? PausedUntil { get; set; }
    public DateTimeOffset HourStartedAt { get; set; }
    public int HourRequests { get; set; }
    public DateTimeOffset DayStartedAt { get; set; }
    public int DayRequests { get; set; }
    // Tanda en curso: peticiones seguidas desde el último descanso y la última que salió.
    public int BurstRequests { get; set; }
    public DateTimeOffset? LastRequestAt { get; set; }
    // Cambia cada vez que toca empezar con una sesión nueva (cookies vacías); cada proceso lo compara con el suyo.
    public int SessionEpoch { get; set; }
    // Por qué está en pausa (PauseKinds) y el detalle para la administración.
    public string? PauseKind { get; set; }
    public string? PauseReason { get; set; }
    // Rechazos seguidos (páginas vacías también con sesión nueva); vuelve a 0 con la primera página buena.
    public int RejectionStreak { get; set; }
}

internal sealed class FederationHttpCacheConfiguration : IEntityTypeConfiguration<FederationHttpCache>
{
    public void Configure(EntityTypeBuilder<FederationHttpCache> b)
    {
        b.ToTable("FederationHttpCache");
        b.HasKey(x => x.Key);
        b.Property(x => x.Key).HasMaxLength(64);
        b.Property(x => x.Url).HasMaxLength(2048).IsRequired();
        b.Property(x => x.ContentType).HasMaxLength(200);
    }
}

internal sealed class FederationRequestStateConfiguration : IEntityTypeConfiguration<FederationRequestState>
{
    public void Configure(EntityTypeBuilder<FederationRequestState> b)
    {
        b.ToTable("FederationRequestStates");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).HasMaxLength(50);
        b.Property(x => x.PauseKind).HasMaxLength(20);
        b.Property(x => x.PauseReason).HasMaxLength(500);
    }
}
