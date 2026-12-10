using Atilen.Domain.Coaches;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Atilen.Infrastructure.Persistence.Configurations;

internal sealed class CoachQualificationConfiguration : IEntityTypeConfiguration<CoachQualification>
{
    public void Configure(EntityTypeBuilder<CoachQualification> builder)
    {
        builder.ToTable("CoachQualifications");
        builder.ConfigureAggregate();

        builder.Property(q => q.Kind).HasConversion<string>().HasMaxLength(20);
        builder.Property(q => q.Title).HasMaxLength(CoachQualification.TitleMaxLength).IsRequired();
        builder.Property(q => q.Institution).HasMaxLength(CoachQualification.InstitutionMaxLength);
        builder.Property(q => q.Details).HasMaxLength(CoachQualification.DetailsMaxLength);

        // El documento, en la misma fila con prefijo Document_; sin documento, todas sus columnas a null.
        builder.OwnsOne(q => q.Document, document =>
        {
            document.Property(d => d.FileName).HasColumnName("Document_FileName").HasMaxLength(QualificationDocument.FileNameMaxLength).IsRequired();
            document.Property(d => d.ContentType).HasColumnName("Document_ContentType").HasMaxLength(50).IsRequired();
            document.Property(d => d.SizeBytes).HasColumnName("Document_SizeBytes");
            document.Property(d => d.StorageKey).HasColumnName("Document_StorageKey").HasMaxLength(100).IsRequired();
            document.Property(d => d.UploadedAt).HasColumnName("Document_UploadedAt");
        });

        builder.HasOne<Coach>().WithMany().HasForeignKey(q => q.CoachId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(q => q.CoachId);
    }
}
