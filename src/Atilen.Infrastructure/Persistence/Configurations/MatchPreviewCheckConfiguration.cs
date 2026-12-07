using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Atilen.Domain.Matches;

namespace Atilen.Infrastructure.Persistence.Configurations;

// Solo en la base del entorno (cada uno lo calcula con sus partidos) y sin claves ajenas: ver MatchPreviewCheck.
internal sealed class MatchPreviewCheckConfiguration : IEntityTypeConfiguration<MatchPreviewCheck>
{
    public void Configure(EntityTypeBuilder<MatchPreviewCheck> builder)
    {
        builder.ToTable("MatchPreviewChecks");
        builder.HasKey(c => c.MatchId);
        builder.Property(c => c.MatchId).ValueGeneratedNever();
        builder.Property(c => c.Pick).HasConversion<string>().HasMaxLength(10);
        builder.Property(c => c.MostLikelyScore).HasMaxLength(MatchPreviewCheck.MaxScoreLength).IsRequired();
        builder.Ignore(c => c.Result);

        // Los aciertos se leen por temporada (la elegida) y se cuentan por liga y jornada.
        builder.HasIndex(c => new { c.SeasonId, c.Matchday });
        builder.HasIndex(c => new { c.CompetitionId, c.SeasonId });
    }
}
