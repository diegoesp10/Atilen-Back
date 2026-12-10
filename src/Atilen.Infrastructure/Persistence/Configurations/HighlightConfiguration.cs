using Atilen.Domain.Coaches;
using Atilen.Domain.Highlights;
using Atilen.Domain.Players;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Atilen.Infrastructure.Persistence.Configurations;

internal sealed class HighlightClipConfiguration : IEntityTypeConfiguration<HighlightClip>
{
    public void Configure(EntityTypeBuilder<HighlightClip> builder)
    {
        builder.ToTable("HighlightClips");
        builder.ConfigureAggregate();
        builder.Ignore(c => c.DurationSeconds);
        builder.Ignore(c => c.IsReady);

        builder.Property(c => c.StartSeconds).HasPrecision(7, 1);
        builder.Property(c => c.EndSeconds).HasPrecision(7, 1);
        builder.Property(c => c.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(c => c.Error).HasMaxLength(HighlightClip.MaxErrorLength);
        builder.Property(c => c.StorageKey).HasMaxLength(500);

        // Sin claves ajenas al vídeo, la plantilla, el equipo ni el partido: la jugada sigue aunque se borre el vídeo (y su
        // espacio sigue contando en el club del equipo).
        // El mismo tramo del mismo vídeo es un solo recorte, aunque lo guarden a la vez dos cuentas.
        builder.HasIndex(c => new { c.VideoId, c.StartSeconds, c.EndSeconds }).IsUnique();
        builder.HasIndex(c => c.Status);
        builder.HasIndex(c => c.TeamId);
    }
}

internal sealed class HighlightPosterConfiguration : IEntityTypeConfiguration<HighlightPoster>
{
    public void Configure(EntityTypeBuilder<HighlightPoster> builder)
    {
        builder.ToTable("HighlightPosters");
        builder.HasKey(p => p.ClipId);
        builder.Property(p => p.ClipId).ValueGeneratedNever();
        builder.Property(p => p.Content).IsRequired();

        builder.HasOne<HighlightClip>().WithOne().HasForeignKey<HighlightPoster>(p => p.ClipId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class HighlightConfiguration : IEntityTypeConfiguration<Highlight>
{
    public void Configure(EntityTypeBuilder<Highlight> builder)
    {
        // Cada jugada es de una cuenta de técnico o de jugador.
        builder.ToTable("Highlights", t => t.HasCheckConstraint("CK_Highlights_Owner",
            "([OwnerCoachId] IS NOT NULL AND [OwnerPlayerId] IS NULL) OR ([OwnerCoachId] IS NULL AND [OwnerPlayerId] IS NOT NULL)"));
        builder.ConfigureAggregate();

        builder.Property(h => h.Title).HasMaxLength(Highlight.MaxTitleLength).IsRequired();
        builder.Property(h => h.Kind).HasConversion<string>().HasMaxLength(20);
        builder.Property(h => h.Origin).HasConversion<string>().HasMaxLength(20);
        builder.Property(h => h.SentByName).HasMaxLength(Highlight.MaxSenderNameLength);

        // El recorte solo se borra cuando ya no lo tiene ninguna cuenta; las jugadas se van con la cuenta.
        builder.HasOne<HighlightClip>().WithMany().HasForeignKey(h => h.ClipId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Coach>().WithMany().HasForeignKey(h => h.OwnerCoachId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Player>().WithMany().HasForeignKey(h => h.OwnerPlayerId).OnDelete(DeleteBehavior.Cascade);
        // Los técnicos no se borran (al darse de baja quedan como «Técnico dado de baja»).
        builder.HasOne<Coach>().WithMany().HasForeignKey(h => h.SentByCoachId).OnDelete(DeleteBehavior.NoAction);

        // Los protagonistas, sin clave ajena a la ficha de la plantilla (si la plantilla se borra, la jugada sigue).
        builder.OwnsMany(h => h.Players, players =>
        {
            players.ToTable("HighlightPlayers");
            players.WithOwner().HasForeignKey("HighlightId");
            players.Property(p => p.SquadPlayerId).ValueGeneratedNever();
            players.HasKey("HighlightId", nameof(HighlightPlayer.SquadPlayerId));
        });
        builder.Navigation(h => h.Players).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasIndex(h => h.OwnerUserId);
        // Una cuenta no guarda dos veces el mismo tramo.
        builder.HasIndex(h => new { h.ClipId, h.OwnerUserId }).IsUnique();
        builder.HasIndex(h => h.OwnerCoachId);
        builder.HasIndex(h => h.SentByCoachId);
        // Las que le cubre un club a cada jugador (y las que pasan a su cuenta cuando lo deja).
        builder.HasIndex(h => new { h.OwnerPlayerId, h.CoveredByClubId });
        // Sin clave ajena al club, como el recorte: si el club desaparece, la jugada sigue.
        builder.HasIndex(h => new { h.ClipId, h.CoveredByClubId });
    }
}
