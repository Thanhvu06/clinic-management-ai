using System;
using ClinicManagement.Domain.Entities;
using ClinicManagement.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace ClinicManagement.Infrastructure.Persistence;

public class AppDbContext : IdentityDbContext<ApplicationUser, IdentityRole<Guid>, Guid>
{
    public AppDbContext(DbContextOptions<AppDbContext> options, ClinicManagement.Application.Common.Interfaces.IClinicOperatingHoursPolicy? operatingHours = null) : base(options)
    {
        OperatingHours = operatingHours ?? Schedules.ClinicOperatingHoursPolicy.Standard;
    }

    public ClinicManagement.Application.Common.Interfaces.IClinicOperatingHoursPolicy OperatingHours { get; }

    public DbSet<Specialty> Specialties { get; set; } = null!;
    public DbSet<Icd10Code> Icd10Codes { get; set; } = null!;
    public DbSet<Doctor> Doctors { get; set; } = null!;
    public DbSet<DoctorSpecialty> DoctorSpecialties { get; set; } = null!;
    public DbSet<Patient> Patients { get; set; } = null!;
    public DbSet<DoctorWorkSchedule> DoctorWorkSchedules { get; set; } = null!;
    public DbSet<DoctorLeaveRequest> DoctorLeaveRequests { get; set; } = null!;
    public DbSet<ClinicClosedDay> ClinicClosedDays { get; set; } = null!;
    public DbSet<AppointmentSlot> AppointmentSlots { get; set; } = null!;
    public DbSet<Appointment> Appointments { get; set; } = null!;
    public DbSet<AppointmentHistory> AppointmentHistories { get; set; } = null!;
    public DbSet<AppointmentChangeRequest> AppointmentChangeRequests { get; set; } = null!;
    public DbSet<VisitSummary> VisitSummaries { get; set; } = null!;
    public DbSet<AppointmentVitalSigns> AppointmentVitalSigns { get; set; } = null!;
    public DbSet<RevisitRequest> RevisitRequests { get; set; } = null!;
    public DbSet<AiSuggestionLog> AiSuggestionLogs { get; set; } = null!;
    public DbSet<SystemAuditLog> SystemAuditLogs { get; set; } = null!;
    public DbSet<AiSelectionSnapshot> AiSelectionSnapshots { get; set; } = null!;
    public DbSet<AiCancelledDraftScope> AiCancelledDraftScopes { get; set; } = null!;
    public DbSet<AiSession> AiSessions { get; set; } = null!;
    public DbSet<AiAuditLog> AiAuditLogs { get; set; } = null!;
    public DbSet<AiBookingConfirmation> AiBookingConfirmations { get; set; } = null!;
    public DbSet<AiPendingToolAction> AiPendingToolActions { get; set; } = null!;
    public DbSet<AiUnansweredQuestion> AiUnansweredQuestions { get; set; } = null!;
    
    // Pharmacy
    public DbSet<Medicine> Medicines { get; set; } = null!;
    public DbSet<MedicineCategory> MedicineCategories { get; set; } = null!;
    public DbSet<Prescription> Prescriptions { get; set; } = null!;
    public DbSet<DrugClassMember> DrugClassMembers { get; set; } = null!;
    public DbSet<DrugAllergyCrossReaction> DrugAllergyCrossReactions { get; set; } = null!;
    public DbSet<DrugInteractionRule> DrugInteractionRules { get; set; } = null!;
    public DbSet<PrescriptionItem> PrescriptionItems { get; set; } = null!;
    public DbSet<MedicineStockTransaction> MedicineStockTransactions { get; set; } = null!;
    public DbSet<MedicineBatch> MedicineBatches { get; set; } = null!;

    // Health Packages
    public DbSet<HealthPackage> HealthPackages { get; set; } = null!;
    public DbSet<HealthPackageRegistration> HealthPackageRegistrations { get; set; } = null!;

    // Clinic Locations
    public DbSet<ClinicLocation> ClinicLocations { get; set; } = null!;

    // Organization & Facilities
    public DbSet<Facility> Facilities { get; set; } = null!;
    public DbSet<Building> Buildings { get; set; } = null!;
    public DbSet<Department> Departments { get; set; } = null!;
    public DbSet<Room> Rooms { get; set; } = null!;
    public DbSet<Bed> Beds { get; set; } = null!;
    public DbSet<StaffFacilityAssignment> StaffFacilityAssignments { get; set; } = null!;

    // Outpatient Care Visits & Queues
    public DbSet<PatientVisit> PatientVisits { get; set; } = null!;
    public DbSet<DailyQueueSequence> DailyQueueSequences { get; set; } = null!;

    // MPI (Master Patient Index)
    public DbSet<PatientAllergy> PatientAllergies { get; set; } = null!;
    public DbSet<EmergencyContact> EmergencyContacts { get; set; } = null!;
    public DbSet<MrnSequence> MrnSequences { get; set; } = null!;

    // Notifications
    public DbSet<Notification> Notifications { get; set; } = null!;

    // Billing
    public DbSet<Invoice> Invoices { get; set; } = null!;
    public DbSet<InvoiceItem> InvoiceItems { get; set; } = null!;
    public DbSet<Payment> Payments { get; set; } = null!;
    public DbSet<IdempotencyRecord> IdempotencyRecords { get; set; } = null!;

    // Diagnostics
    public DbSet<DiagnosticService> DiagnosticServices { get; set; } = null!;
    public DbSet<DiagnosticOrder> DiagnosticOrders { get; set; } = null!;
    public DbSet<DiagnosticOrderItem> DiagnosticOrderItems { get; set; } = null!;
    public DbSet<DiagnosticResult> DiagnosticResults { get; set; } = null!;
    public DbSet<DiagnosticResultAttachment> DiagnosticResultAttachments { get; set; } = null!;
    public DbSet<DiagnosticServiceParameter> DiagnosticServiceParameters { get; set; } = null!;
    public DbSet<DiagnosticResultValue> DiagnosticResultValues { get; set; } = null!;

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.Entity<DiagnosticResult>().Property(r => r.HasCriticalValue).HasDefaultValue(false);
        
        builder.Entity<PrescriptionItem>()
            .HasKey(pi => new { pi.PrescriptionId, pi.MedicineId });

        builder.Entity<Prescription>(b =>
        {
            b.Property(p => p.RowVersion)
                .IsRowVersion();

            b.HasOne(p => p.PatientVisit)
                .WithMany(pv => pv.Prescriptions)
                .HasForeignKey(p => p.PatientVisitId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<ClinicLocation>(b =>
        {
            b.HasIndex(l => l.Code).IsUnique();
            b.HasIndex(l => l.IsActive);
        });

        builder.Entity<HealthPackageRegistration>(b =>
        {
            b.HasIndex(r => r.RegistrationCode).IsUnique();
            b.Property(r => r.PackagePrice).HasPrecision(18, 2);
            b.HasIndex(r => r.PatientId);
            b.HasIndex(r => r.Status);
            b.HasOne(r => r.HealthPackage)
                .WithMany()
                .HasForeignKey(r => r.HealthPackageId)
                .OnDelete(DeleteBehavior.Restrict);
            b.HasOne(r => r.Patient)
                .WithMany()
                .HasForeignKey(r => r.PatientId)
                .OnDelete(DeleteBehavior.Restrict);
        });
            
        builder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
        DisplayCodeConfiguration.Configure(builder, Database.IsSqlServer());

        // SQL datetime values do not retain Kind. Mark UTC columns on materialization
        // without shifting their stored ticks or changing local date/time properties.
        var utcConverter = new ValueConverter<DateTime, DateTime>(
            value => value, value => DateTime.SpecifyKind(value, DateTimeKind.Utc));
        foreach (var property in builder.Model.GetEntityTypes().SelectMany(entity => entity.GetProperties()))
        {
            if (property.Name.EndsWith("Utc", StringComparison.Ordinal) &&
                (property.ClrType == typeof(DateTime) || property.ClrType == typeof(DateTime?)))
                property.SetValueConverter(utcConverter);
        }

        builder.Entity<AppointmentHistory>().Property(x => x.CreatedAt).HasConversion(utcConverter);
        builder.Entity<SystemAuditLog>().Property(x => x.CreatedAt).HasConversion(utcConverter);
        builder.Entity<AppointmentChangeRequest>().Property(x => x.CreatedAt).HasConversion(utcConverter);
        builder.Entity<AppointmentChangeRequest>().Property(x => x.ProcessedAt).HasConversion(utcConverter);
        builder.Entity<Prescription>().Property(x => x.DispensedAt).HasConversion(utcConverter);
        builder.Entity<Prescription>().Property(x => x.CreatedAt).HasConversion(utcConverter);
        builder.Entity<MedicineStockTransaction>().Property(x => x.CreatedAt).HasConversion(utcConverter);
        builder.Entity<MedicineBatch>().Property(x => x.ReceivedAt).HasConversion(utcConverter);
        builder.Entity<MedicineBatch>().Property(x => x.DisposedAt).HasConversion(utcConverter);
        builder.Entity<Medicine>().Property(x => x.CreatedAt).HasConversion(utcConverter);
        builder.Entity<Medicine>().Property(x => x.UpdatedAt).HasConversion(utcConverter);

        if (Database.ProviderName == "Microsoft.EntityFrameworkCore.Sqlite")
        {
            foreach (var entityType in builder.Model.GetEntityTypes())
            {
                foreach (var property in entityType.GetProperties())
                {
                    if (property.IsConcurrencyToken && property.ClrType == typeof(byte[]))
                    {
                        property.ValueGenerated = Microsoft.EntityFrameworkCore.Metadata.ValueGenerated.Never;
                    }
                }

                var checkConstraints = System.Linq.Enumerable.ToList(entityType.GetCheckConstraints());
                foreach (var constraint in checkConstraints)
                {
                    if (constraint.Name != null && constraint.Sql != null && (constraint.Sql.Contains("DATEDIFF") || constraint.Sql.Contains("MINUTE")))
                    {
                        entityType.RemoveCheckConstraint(constraint.Name);
                    }
                }
            }
        }
    }

    public override System.Threading.Tasks.Task<int> SaveChangesAsync(System.Threading.CancellationToken cancellationToken = default)
    {
        if (Database.ProviderName == "Microsoft.EntityFrameworkCore.Sqlite")
        {
            foreach (var entry in ChangeTracker.Entries())
            {
                if (entry.State == EntityState.Added || entry.State == EntityState.Modified)
                {
                    var rowVersionProp = entry.Properties.FirstOrDefault(p => p.Metadata.IsConcurrencyToken && p.Metadata.ClrType == typeof(byte[]));
                    if (rowVersionProp != null)
                    {
                        rowVersionProp.CurrentValue = Guid.NewGuid().ToByteArray();
                    }
                }
            }
        }
        return base.SaveChangesAsync(cancellationToken);
    }
}
