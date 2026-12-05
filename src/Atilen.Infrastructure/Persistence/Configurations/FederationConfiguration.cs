using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Atilen.Domain.Federations;

namespace Atilen.Infrastructure.Persistence.Configurations;

// Una fila por federación con correo: la nacional (Community a null) y la de cada comunidad. El índice único va sin filtro,
// para que la nacional (el null) tampoco pueda repetirse.
internal sealed class FederationContactConfiguration : IEntityTypeConfiguration<FederationContact>
{
    public const int CommunityLength = 30;

    public void Configure(EntityTypeBuilder<FederationContact> builder)
    {
        builder.ToTable("FederationContacts");
        builder.ConfigureAggregate();
        builder.Ignore(c => c.IsNational);
        builder.Property(c => c.Community).HasConversion<string>().HasMaxLength(CommunityLength);
        builder.Property(c => c.Email).HasMaxLength(FederationContact.MaxEmailLength).IsRequired();
        builder.Property(c => c.Name).HasMaxLength(FederationContact.MaxNameLength);

        builder.HasIndex(c => c.Community).IsUnique().HasFilter(null);
    }
}
