using Atilen.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Atilen.Infrastructure.Persistence.Configurations;

// El esquema 3 de Identity (el de las passkeys) acorta a 128 las columnas de los tokens y de los inicios de sesión externos
// y limita el teléfono a 256. Se quedan como estaban: las de los tokens son parte de su clave primaria (SQL Server no las
// cambia sin rehacerla), no hay inicios de sesión externos ni teléfono, y lo que se guarda en ellas es corto.
internal sealed class IdentityColumnsConfiguration :
    IEntityTypeConfiguration<IdentityUserToken<Guid>>,
    IEntityTypeConfiguration<IdentityUserLogin<Guid>>,
    IEntityTypeConfiguration<ApplicationUser>
{
    public void Configure(EntityTypeBuilder<IdentityUserToken<Guid>> builder)
    {
        builder.Property(t => t.LoginProvider).Metadata.SetMaxLength(null);
        builder.Property(t => t.Name).Metadata.SetMaxLength(null);
    }

    public void Configure(EntityTypeBuilder<IdentityUserLogin<Guid>> builder)
    {
        builder.Property(l => l.LoginProvider).Metadata.SetMaxLength(null);
        builder.Property(l => l.ProviderKey).Metadata.SetMaxLength(null);
    }

    public void Configure(EntityTypeBuilder<ApplicationUser> builder) =>
        builder.Property(u => u.PhoneNumber).Metadata.SetMaxLength(null);
}
