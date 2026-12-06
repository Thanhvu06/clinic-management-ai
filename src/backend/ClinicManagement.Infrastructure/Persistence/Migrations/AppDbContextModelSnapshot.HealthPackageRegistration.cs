using System;
using Microsoft.EntityFrameworkCore;

#nullable disable

namespace ClinicManagement.Infrastructure.Persistence.Migrations;

partial class AppDbContextModelSnapshot
{
    private static void BuildHealthPackageRegistration(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity("ClinicManagement.Domain.Entities.HealthPackageRegistration", b =>
            {
                b.Property<long>("Id")
                    .ValueGeneratedOnAdd()
                    .HasColumnType("bigint");

                SqlServerPropertyBuilderExtensions.UseIdentityColumn(b.Property<long>("Id"));

                b.Property<string>("AdminNotes")
                    .HasMaxLength(1000)
                    .HasColumnType("nvarchar(1000)");

                b.Property<string>("CancellationReason")
                    .HasMaxLength(500)
                    .HasColumnType("nvarchar(500)");

                b.Property<string>("ContactPhone")
                    .IsRequired()
                    .HasMaxLength(20)
                    .HasColumnType("nvarchar(20)");

                b.Property<DateTime>("CreatedAt")
                    .HasColumnType("datetime2");

                b.Property<long>("HealthPackageId")
                    .HasColumnType("bigint");

                b.Property<string>("Note")
                    .HasMaxLength(1000)
                    .HasColumnType("nvarchar(1000)");

                b.Property<decimal>("PackagePrice")
                    .HasPrecision(18, 2)
                    .HasColumnType("decimal(18,2)");

                b.Property<long>("PatientId")
                    .HasColumnType("bigint");

                b.Property<DateOnly>("PreferredDate")
                    .HasColumnType("date");

                b.Property<string>("RegistrationCode")
                    .IsRequired()
                    .HasMaxLength(50)
                    .HasColumnType("nvarchar(50)");

                b.Property<string>("ShortCode")
                    .IsRequired()
                    .ValueGeneratedOnAdd()
                    .HasMaxLength(21)
                    .HasColumnType("nvarchar(21)")
                    .HasDefaultValueSql("CONCAT(N'DK', FORMAT(NEXT VALUE FOR [dbo].[DKDisplayCodeSequence], '0000', 'en-US'))");

                b.Property<int>("Status")
                    .HasColumnType("int");

                b.Property<DateTime?>("UpdatedAt")
                    .HasColumnType("datetime2");

                b.HasKey("Id");

                b.HasIndex("HealthPackageId");

                b.HasIndex("PatientId");

                b.HasIndex("RegistrationCode")
                    .IsUnique();

                b.HasIndex("ShortCode")
                    .IsUnique();

                b.HasIndex("Status");

                b.ToTable("HealthPackageRegistrations");
            });
    }
}
