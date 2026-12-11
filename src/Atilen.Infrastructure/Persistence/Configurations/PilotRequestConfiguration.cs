using Atilen.Domain.Clubs;
using Atilen.Domain.Pilot;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Atilen.Infrastructure.Persistence.Configurations;

internal sealed class PilotRequestConfiguration : IEntityTypeConfiguration<PilotRequest>
{
    public void Configure(EntityTypeBuilder<PilotRequest> builder)
    {
        builder.ToTable("PilotRequests");
        builder.ConfigureAggregate();

        builder.Property(r => r.ClubName).HasMaxLength(PilotRequest.NameMaxLength).IsRequired();
        builder.Property(r => r.ContactName).HasMaxLength(PilotRequest.NameMaxLength).IsRequired();
        builder.Property(r => r.Role).HasMaxLength(PilotRequest.RoleMaxLength);
        builder.Property(r => r.Email).HasMaxLength(PilotRequest.EmailMaxLength).IsRequired();
        builder.Property(r => r.Phone).HasMaxLength(PilotRequest.PhoneMaxLength);
        builder.Property(r => r.Teams).HasMaxLength(PilotRequest.TeamsMaxLength);
        builder.Property(r => r.Message).HasMaxLength(PilotRequest.MessageMaxLength);
        builder.Property(r => r.Status).HasConversion<string>().HasMaxLength(20);
        builder.HasIndex(r => new { r.Email, r.CreatedAt });

        builder.HasOne<ClubInvitation>().WithMany().HasForeignKey(r => r.InvitationId).OnDelete(DeleteBehavior.SetNull);
    }
}
