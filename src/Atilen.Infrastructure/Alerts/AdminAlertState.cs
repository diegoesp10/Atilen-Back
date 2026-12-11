using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Atilen.Infrastructure.Alerts;

// Cuándo se avisó por última vez de cada cosa (la clave del aviso): en la base del entorno, para que un reinicio no
// repita el correo. Se borra cuando lo avisado vuelve a ir bien.
internal sealed class AdminAlertState
{
    public string Key { get; set; } = "";
    public DateTimeOffset LastSentAt { get; set; }
}

internal sealed class AdminAlertStateConfiguration : IEntityTypeConfiguration<AdminAlertState>
{
    public void Configure(EntityTypeBuilder<AdminAlertState> b)
    {
        b.ToTable("AdminAlertStates");
        b.HasKey(x => x.Key);
        b.Property(x => x.Key).HasMaxLength(200);
    }
}
