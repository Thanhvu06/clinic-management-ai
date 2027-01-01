using ClinicManagement.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClinicManagement.Infrastructure.Persistence.Configurations;

public class ClinicClosedDayConfiguration : IEntityTypeConfiguration<ClinicClosedDay>
{
    public void Configure(EntityTypeBuilder<ClinicClosedDay> builder)
    {
        builder.ToTable("ClinicClosedDays");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.ClosedDate)
            .IsRequired();

        builder.Property(x => x.Reason)
            .IsRequired()
            .HasMaxLength(200);

        builder.Property(x => x.CreatedByUserId)
            .IsRequired();

        builder.Property(x => x.CreatedAtUtc)
            .IsRequired();

        builder.HasIndex(x => x.ClosedDate)
            .IsUnique();
    }
}
