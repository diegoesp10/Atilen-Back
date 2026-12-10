using Atilen.Domain.Clubs;
using Atilen.Domain.Coaches;
using Atilen.Domain.Competitions;
using Atilen.Domain.Teams;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Atilen.Infrastructure.Persistence.Configurations;

internal sealed class ClubConfiguration : IEntityTypeConfiguration<Club>
{
    public void Configure(EntityTypeBuilder<Club> builder)
    {
        builder.ToTable("Clubs");
        builder.ConfigureAggregate();
        builder.Ignore(c => c.IsVerified);
        builder.Ignore(c => c.StoragePacks);

        builder.Property(c => c.Name).HasMaxLength(120).IsRequired();
        builder.Property(c => c.NormalizedName).HasMaxLength(120).IsRequired();
        builder.Property(c => c.Community).HasConversion<string>().HasMaxLength(FederationContactConfiguration.CommunityLength);

        // La web y las redes sociales en la misma tabla, con prefijo Social_. La navegación es obligatoria (existe siempre,
        // vacía si el club no ha puesto ninguna) para que EF no deduzca su existencia de las columnas nulas.
        builder.OwnsOne(c => c.SocialLinks, social =>
        {
            social.Property(s => s.Website).HasColumnName("Social_Website").HasMaxLength(SocialLinks.MaxUrlLength);
            social.Property(s => s.Instagram).HasColumnName("Social_Instagram").HasMaxLength(SocialLinks.MaxUrlLength);
            social.Property(s => s.X).HasColumnName("Social_X").HasMaxLength(SocialLinks.MaxUrlLength);
            social.Property(s => s.Facebook).HasColumnName("Social_Facebook").HasMaxLength(SocialLinks.MaxUrlLength);
            social.Property(s => s.TikTok).HasColumnName("Social_TikTok").HasMaxLength(SocialLinks.MaxUrlLength);
            social.Property(s => s.YouTube).HasColumnName("Social_YouTube").HasMaxLength(SocialLinks.MaxUrlLength);
        });
        builder.Navigation(c => c.SocialLinks).IsRequired();

        builder.HasIndex(c => c.UserId).IsUnique();

        // Una sola cuenta por club.
        // Un club abierto por nombre del catálogo: el cerrado (dado de baja) no impide que el club vuelva con otra cuenta.
        builder.HasIndex(c => c.NormalizedName).IsUnique().HasFilter("[ClosedAt] IS NULL");

        builder.HasMany(c => c.Teams).WithOne().HasForeignKey(t => t.ClubId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(c => c.Teams).UsePropertyAccessMode(PropertyAccessMode.Field).AutoInclude();
    }
}

internal sealed class ClubInvitationConfiguration : IEntityTypeConfiguration<ClubInvitation>
{
    public void Configure(EntityTypeBuilder<ClubInvitation> builder)
    {
        builder.ToTable("ClubInvitations");
        builder.ConfigureAggregate();

        builder.Property(i => i.Code).HasMaxLength(20).IsRequired();
        builder.Property(i => i.Note).HasMaxLength(200);
        builder.HasIndex(i => i.Code).IsUnique();

        builder.HasOne<Club>().WithMany().HasForeignKey(i => i.ClubId).OnDelete(DeleteBehavior.SetNull);
        builder.HasOne<Team>().WithMany().HasForeignKey(i => i.TeamId).OnDelete(DeleteBehavior.SetNull);
    }
}

internal sealed class ClubTeamConfiguration : IEntityTypeConfiguration<ClubTeam>
{
    public void Configure(EntityTypeBuilder<ClubTeam> builder)
    {
        builder.ToTable("ClubTeams");
        builder.HasKey(t => t.Id);
        builder.Property(t => t.Id).ValueGeneratedNever();

        builder.HasOne<Team>().WithMany().HasForeignKey(t => t.TeamId).OnDelete(DeleteBehavior.Cascade);

        // Un equipo solo puede pertenecer a un club.
        builder.HasIndex(t => t.TeamId).IsUnique();
    }
}

internal sealed class CoachAppointmentConfiguration : IEntityTypeConfiguration<CoachAppointment>
{
    public void Configure(EntityTypeBuilder<CoachAppointment> builder)
    {
        builder.ToTable("CoachAppointments");
        builder.ConfigureAggregate();
        builder.Ignore(a => a.IsRedeemed);
        builder.Ignore(a => a.IsRevoked);

        builder.Property(a => a.CoachName).HasMaxLength(100).IsRequired();
        builder.Property(a => a.NormalizedCoachName).HasMaxLength(100).IsRequired();
        builder.Property(a => a.Email).HasMaxLength(256);
        builder.Property(a => a.Role).HasConversion<string>().HasMaxLength(20);
        builder.Property(a => a.AccessCode).HasMaxLength(20).IsRequired();

        builder.HasOne<Club>().WithMany().HasForeignKey(a => a.ClubId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Team>().WithMany().HasForeignKey(a => a.TeamId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Season>().WithMany().HasForeignKey(a => a.SeasonId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Coach>().WithMany().HasForeignKey(a => a.CoachId).OnDelete(DeleteBehavior.SetNull);

        builder.HasIndex(a => a.AccessCode).IsUnique();
        builder.HasIndex(a => a.ClubId);
        builder.HasIndex(a => a.CoachId);
        builder.HasIndex(a => new { a.TeamId, a.SeasonId });
    }
}
