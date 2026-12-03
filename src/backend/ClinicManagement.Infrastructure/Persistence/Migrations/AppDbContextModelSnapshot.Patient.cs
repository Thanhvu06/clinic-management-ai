using System;
using Microsoft.EntityFrameworkCore;

#nullable disable

namespace ClinicManagement.Infrastructure.Persistence.Migrations;

partial class AppDbContextModelSnapshot
{
    private static void BuildPatient(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity("ClinicManagement.Domain.Entities.Patient", b =>
            {
                b.Property<long>("Id")
                    .ValueGeneratedOnAdd()
                    .HasColumnType("bigint");

                SqlServerPropertyBuilderExtensions.UseIdentityColumn(b.Property<long>("Id"));

                b.Property<string>("Address")
                    .HasColumnType("nvarchar(max)");

                b.Property<string>("BhytNumber")
                    .HasMaxLength(50)
                    .HasColumnType("nvarchar(50)");

                b.Property<string>("BloodType")
                    .HasMaxLength(10)
                    .HasColumnType("nvarchar(10)");

                b.Property<DateTime?>("CreatedAtUtc")
                    .HasColumnType("datetime2");

                b.Property<DateOnly?>("DateOfBirth")
                    .HasColumnType("date");

                b.Property<string>("Email")
                    .HasMaxLength(150)
                    .HasColumnType("nvarchar(150)");

                b.Property<string>("FullName")
                    .IsRequired()
                    .HasMaxLength(200)
                    .HasColumnType("nvarchar(200)");

                b.Property<string>("Gender")
                    .HasColumnType("nvarchar(max)");

                b.Property<string>("MedicalRecordNumber")
                    .IsRequired()
                    .HasMaxLength(50)
                    .HasColumnType("nvarchar(50)");

                b.Property<string>("NationalId")
                    .HasMaxLength(50)
                    .HasColumnType("nvarchar(50)");

                b.Property<string>("PhoneNumber")
                    .HasMaxLength(50)
                    .HasColumnType("nvarchar(50)");

                b.Property<long?>("PrimaryFacilityId")
                    .HasColumnType("bigint");

                b.Property<string>("RhFactor")
                    .HasMaxLength(10)
                    .HasColumnType("nvarchar(10)");

                b.Property<string>("ShortCode")
                    .IsRequired()
                    .ValueGeneratedOnAdd()
                    .HasMaxLength(21)
                    .HasColumnType("nvarchar(21)")
                    .HasDefaultValueSql("CONCAT(N'BN', FORMAT(NEXT VALUE FOR [dbo].[BNDisplayCodeSequence], '0000', 'en-US'))");

                b.Property<Guid?>("UserId")
                    .HasColumnType("uniqueidentifier");

                b.HasKey("Id");

                b.HasIndex("BhytNumber");

                b.HasIndex("CreatedAtUtc");

                b.HasIndex("MedicalRecordNumber")
                    .IsUnique();

                b.HasIndex("NationalId")
                    .IsUnique()
                    .HasFilter("[NationalId] IS NOT NULL");

                b.HasIndex("PrimaryFacilityId");

                b.HasIndex("ShortCode")
                    .IsUnique();

                b.HasIndex("UserId")
                    .IsUnique()
                    .HasFilter("[UserId] IS NOT NULL");

                b.ToTable("Patients", (string)null);
            });
    }
}
