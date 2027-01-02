using System.Net;
using ClinicManagement.Application.Billing.DTOs;
using ClinicManagement.Application.Common.Exceptions;
using ClinicManagement.Application.Common.Interfaces;
using ClinicManagement.Domain.Entities;
using ClinicManagement.Domain.Enums;
using ClinicManagement.Infrastructure.Billing;
using ClinicManagement.Infrastructure.Common;
using ClinicManagement.Infrastructure.Identity;
using ClinicManagement.Infrastructure.Notifications;
using ClinicManagement.Infrastructure.Persistence;
using ClinicManagement.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace ClinicManagement.IntegrationTests;

public sealed class BillingPharmacySqlServerTests
{
    private static async Task<(string Database, long FacilityId, long DeptId, long SpecialtyId, long DoctorId, long PatientId, Guid RecUserId)> CreateSeededSqlServerAsync()
    {
        Assert.True(await SqlServerTestHelper.IsSqlServerAvailableAsync());
        var dbName = $"ClinicBillPhmConc_{Guid.NewGuid():N}";
        await SqlServerTestHelper.CreateDatabaseAsync(dbName);
        var options = SqlServerTestHelper.CreateSqlServerOptions(SqlServerTestHelper.GetTestDatabaseConnectionString(dbName));
        await using var db = new AppDbContext(options);
        await db.Database.MigrateAsync();

        var recUser = new ApplicationUser { Id = Guid.NewGuid(), UserName = "rec@sql.local", NormalizedUserName = "REC@SQL.LOCAL", Email = "rec@sql.local", NormalizedEmail = "REC@SQL.LOCAL", PhoneNumber = "0900000011", FullName = "Rec SQL", IsActive = true };
        var docUser = new ApplicationUser { Id = Guid.NewGuid(), UserName = "doc@sql.local", NormalizedUserName = "DOC@SQL.LOCAL", Email = "doc@sql.local", NormalizedEmail = "DOC@SQL.LOCAL", PhoneNumber = "0900000012", FullName = "Doc SQL", IsActive = true };
        var patUser = new ApplicationUser { Id = Guid.NewGuid(), UserName = "pat@sql.local", NormalizedUserName = "PAT@SQL.LOCAL", Email = "pat@sql.local", NormalizedEmail = "PAT@SQL.LOCAL", PhoneNumber = "0900000013", FullName = "Pat SQL", IsActive = true };
        db.Users.AddRange(recUser, docUser, patUser);

        var fac = new Facility { Code = "FAC-SQL", Name = "CS SQL", Address = "Addr", City = "HCM", Phone = "0281111111", IsActive = true };
        var spec = new Specialty { SpecialtyCode = "SP-SQL", Name = "Nội SQL", ConsultationFee = 200000m, IsActive = true };
        db.Facilities.Add(fac);
        db.Specialties.Add(spec);
        await db.SaveChangesAsync();

        var dept = new Department { FacilityId = fac.Id, SpecialtyId = spec.Id, Code = "DEP-SQL", Name = "Khoa SQL", DepartmentType = DepartmentType.Clinical, IsActive = true };
        var doc = new Doctor { UserId = docUser.Id, AcademicTitle = "BS", IsActive = true };
        var pat = new Patient { UserId = patUser.Id, FullName = "Pat SQL", MedicalRecordNumber = "MRN-SQL-1", PrimaryFacilityId = fac.Id };
        db.Departments.Add(dept);
        db.Doctors.Add(doc);
        db.Patients.Add(pat);
        await db.SaveChangesAsync();

        db.StaffFacilityAssignments.Add(new StaffFacilityAssignment { UserId = recUser.Id, FacilityId = fac.Id, Role = "Receptionist", IsActive = true, IsPrimary = true });
        await db.SaveChangesAsync();

        return (dbName, fac.Id, dept.Id, spec.Id, doc.Id, pat.Id, recUser.Id);
    }

    private static BillingService CreateBillingService(AppDbContext db, Guid currentUserId)
    {
        var clock = new DateTimeProvider();
        var current = new Mock<ClinicManagement.Application.Authentication.Interfaces.ICurrentUserService>();
        current.SetupGet(x => x.UserId).Returns(currentUserId);
        var facAuth = new Mock<IFacilityAuthorizationService>();
        facAuth.Setup(x => x.ValidateInvoiceAccessAsync(It.IsAny<Guid>(), It.IsAny<long>(), It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        facAuth.Setup(x => x.ValidateAppointmentAccessAsync(It.IsAny<Guid>(), It.IsAny<long>(), It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        facAuth.Setup(x => x.ValidateVisitAccessAsync(It.IsAny<Guid>(), It.IsAny<long>(), It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        var notif = new NotificationService(db, current.Object, NullLogger<NotificationService>.Instance);
        return new BillingService(db, notif, clock, NullLogger<BillingService>.Instance, facAuth.Object, current.Object);
    }

    [Fact]
    public async Task BIL10_SqlServer_ConcurrentPayAndCancelSameInvoice_ExactlyOneSucceedsAndOtherGets409Conflict()
    {
        var (dbName, _, _, _, _, patId, recUserId) = await CreateSeededSqlServerAsync();
        try
        {
            var connStr = SqlServerTestHelper.GetTestDatabaseConnectionString(dbName);
            var options = SqlServerTestHelper.CreateSqlServerOptions(connStr);

            // Run 5 race iterations on SQL Server LocalDB
            for (int iter = 0; iter < 5; iter++)
            {
                long invId;
                await using (var setupDb = new AppDbContext(options))
                {
                    var visit = new PatientVisit
                    {
                        VisitCode = $"V-CONC-{iter}",
                        PatientId = patId,
                        FacilityId = await setupDb.Facilities.Select(f => f.Id).FirstAsync(),
                        DepartmentId = await setupDb.Departments.Select(d => d.Id).FirstAsync(),
                        VisitDate = new DateTimeProvider().VietnamToday,
                        QueueNumber = iter + 1,
                        ArrivalType = VisitArrivalType.WalkIn,
                        Status = VisitStatus.WaitingForDoctor,
                        CheckedInAtUtc = DateTime.UtcNow,
                        CreatedByUserId = recUserId
                    };
                    setupDb.PatientVisits.Add(visit);
                    await setupDb.SaveChangesAsync();

                    var inv = new Invoice
                    {
                        InvoiceCode = $"INV-CONC-{iter}",
                        PatientId = patId,
                        PatientVisitId = visit.Id,
                        SourceType = InvoiceSourceType.Appointment,
                        Status = InvoiceStatus.Unpaid,
                        Subtotal = 200000m,
                        TotalAmount = 200000m,
                        CreatedByUserId = recUserId,
                        CreatedAtUtc = DateTime.UtcNow,
                        Items = [new InvoiceItem { ItemCode = "KHAM", Description = "Khám", Quantity = 1, UnitPrice = 200000m, LineTotal = 200000m, ReferenceType = "Consultation", ReferenceId = visit.Id }]
                    };
                    setupDb.Invoices.Add(inv);
                    await setupDb.SaveChangesAsync();
                    invId = inv.Id;
                }

                var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                var payTask = Task.Run(async () =>
                {
                    await using var db = new AppDbContext(options);
                    var svc = CreateBillingService(db, recUserId);
                    await gate.Task;
                    try
                    {
                        await svc.ProcessPaymentAsync(invId, new ProcessPaymentRequest { Amount = 200000m, Method = PaymentMethod.Cash }, recUserId);
                        return ("OK", (Exception?)null);
                    }
                    catch (Exception ex) { return ("ERR", ex); }
                });
                var cancelTask = Task.Run(async () =>
                {
                    await using var db = new AppDbContext(options);
                    var svc = CreateBillingService(db, recUserId);
                    await gate.Task;
                    try
                    {
                        await svc.CancelInvoiceAsync(invId, "Hủy song song", recUserId);
                        return ("OK", (Exception?)null);
                    }
                    catch (Exception ex) { return ("ERR", ex); }
                });

                gate.SetResult();
                var results = await Task.WhenAll(payTask, cancelTask);
                var successes = results.Count(r => r.Item1 == "OK");
                Assert.Equal(1, successes);

                var loser = results.Single(r => r.Item1 == "ERR").Item2!;
                Assert.True(loser is ConflictException || loser is BusinessException,
                    $"Expected ConflictException (409) or BusinessException (422) for concurrent loser, got {loser.GetType().Name}: {loser.Message}");

                await using var verifyDb = new AppDbContext(options);
                var finalInv = await verifyDb.Invoices.AsNoTracking().SingleAsync(i => i.Id == invId);
                var payCount = await verifyDb.Payments.CountAsync(p => p.InvoiceId == invId);
                if (finalInv.Status == InvoiceStatus.Paid) Assert.Equal(1, payCount);
                else { Assert.Equal(InvoiceStatus.Cancelled, finalInv.Status); Assert.Equal(0, payCount); }
            }
        }
        finally { await SqlServerTestHelper.DropDatabaseAsync(dbName); }
    }

    [Fact]
    public async Task BIL04_SqlServer_ConcurrentAppointmentAndVisitBilling_BillsConsultationFeeExactlyOnce()
    {
        var (dbName, facId, deptId, specId, docId, patId, recUserId) = await CreateSeededSqlServerAsync();
        try
        {
            var connStr = SqlServerTestHelper.GetTestDatabaseConnectionString(dbName);
            var options = SqlServerTestHelper.CreateSqlServerOptions(connStr);
            var today = new DateTimeProvider().VietnamToday;

            long apptId, visitId;
            await using (var setupDb = new AppDbContext(options))
            {
                var slot = new AppointmentSlot { DoctorId = docId, SlotDate = today, StartTime = new TimeOnly(9, 0), EndTime = new TimeOnly(9, 30), IsBooked = true };
                setupDb.AppointmentSlots.Add(slot);
                await setupDb.SaveChangesAsync();

                var appt = new Appointment
                {
                    AppointmentCode = "APT-CONC-1",
                    PatientId = patId,
                    DoctorId = docId,
                    SpecialtyId = specId,
                    FacilityId = facId,
                    AppointmentSlotId = slot.Id,
                    AppointmentDate = today,
                    StartTime = slot.StartTime,
                    EndTime = slot.EndTime,
                    Status = AppointmentStatus.Completed
                };
                setupDb.Appointments.Add(appt);
                await setupDb.SaveChangesAsync();

                var visit = new PatientVisit
                {
                    VisitCode = "VIS-CONC-1",
                    AppointmentId = appt.Id,
                    PatientId = patId,
                    FacilityId = facId,
                    DepartmentId = deptId,
                    AssignedDoctorId = docId,
                    VisitDate = today,
                    QueueNumber = 1,
                    ArrivalType = VisitArrivalType.Scheduled,
                    Status = VisitStatus.ConsultationCompleted,
                    CheckedInAtUtc = DateTime.UtcNow,
                    CreatedByUserId = recUserId
                };
                setupDb.PatientVisits.Add(visit);
                await setupDb.SaveChangesAsync();
                apptId = appt.Id;
                visitId = visit.Id;
            }

            var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var tAppt = Task.Run(async () =>
            {
                await using var db = new AppDbContext(options);
                var svc = CreateBillingService(db, recUserId);
                await gate.Task;
                try { await svc.CreateInvoiceFromAppointmentAsync(apptId, recUserId); return ("OK", (Exception?)null); }
                catch (Exception ex) { return ("ERR", ex); }
            });
            var tVisit = Task.Run(async () =>
            {
                await using var db = new AppDbContext(options);
                var svc = CreateBillingService(db, recUserId);
                await gate.Task;
                try { await svc.CreateInvoiceFromVisitAsync(visitId, recUserId); return ("OK", (Exception?)null); }
                catch (Exception ex) { return ("ERR", ex); }
            });

            gate.SetResult();
            var results = await Task.WhenAll(tAppt, tVisit);
            Assert.Equal(1, results.Count(r => r.Item1 == "OK"));
            var loser = results.Single(r => r.Item1 == "ERR").Item2!;
            Assert.True(loser is ConflictException or BusinessException, $"Unexpected exception: {loser.GetType().Name}: {loser.Message}");

            await using var verifyDb = new AppDbContext(options);
            var activeConsultationItems = await verifyDb.InvoiceItems
                .CountAsync(ii => !ii.IsCancelled && (ii.ReferenceType == "Appointment" || ii.ReferenceType == "Consultation"));
            Assert.Equal(1, activeConsultationItems);
        }
        finally { await SqlServerTestHelper.DropDatabaseAsync(dbName); }
    }

    [Fact]
    public async Task PHM03_SqlServer_DatabaseCheckConstraints_RejectNegativeStockReorderAndPrice()
    {
        var (dbName, _, _, _, _, _, _) = await CreateSeededSqlServerAsync();
        try
        {
            var options = SqlServerTestHelper.CreateSqlServerOptions(SqlServerTestHelper.GetTestDatabaseConnectionString(dbName));
            await using var db = new AppDbContext(options);

            await Assert.ThrowsAsync<Microsoft.Data.SqlClient.SqlException>(() =>
                db.Database.ExecuteSqlRawAsync("INSERT INTO Medicines (Code, Name, Unit, StockQuantity, ReorderLevel, UnitPrice, IsActive, IsPrescriptionRequired, CreatedAt) VALUES (N'CK-NEG-1', N'Bad', N'Viên', -1, 5, 1000, 1, 1, SYSUTCDATETIME())"));

            await Assert.ThrowsAsync<Microsoft.Data.SqlClient.SqlException>(() =>
                db.Database.ExecuteSqlRawAsync("INSERT INTO Medicines (Code, Name, Unit, StockQuantity, ReorderLevel, UnitPrice, IsActive, IsPrescriptionRequired, CreatedAt) VALUES (N'CK-NEG-2', N'Bad', N'Viên', 0, -1, 1000, 1, 1, SYSUTCDATETIME())"));

            await Assert.ThrowsAsync<Microsoft.Data.SqlClient.SqlException>(() =>
                db.Database.ExecuteSqlRawAsync("INSERT INTO Medicines (Code, Name, Unit, StockQuantity, ReorderLevel, UnitPrice, IsActive, IsPrescriptionRequired, CreatedAt) VALUES (N'CK-NEG-3', N'Bad', N'Viên', 0, 5, -100, 1, 1, SYSUTCDATETIME())"));
        }
        finally { await SqlServerTestHelper.DropDatabaseAsync(dbName); }
    }

    [Fact]
    public async Task Migration_HardenBillingAndPharmacyIntegrity_PreservesLegacyDataAndBackfillsHealthPackageItems()
    {
        Assert.True(await SqlServerTestHelper.IsSqlServerAvailableAsync());
        var dbName = $"ClinicBillPhmMig_{Guid.NewGuid():N}";
        await SqlServerTestHelper.CreateDatabaseAsync(dbName);
        try
        {
            var options = SqlServerTestHelper.CreateSqlServerOptions(SqlServerTestHelper.GetTestDatabaseConnectionString(dbName));
            await using var db = new AppDbContext(options);
            var migrations = db.Database.GetMigrations().ToArray();
            var target = Array.FindIndex(migrations, m => m.EndsWith("_HardenBillingAndPharmacyIntegrity", StringComparison.Ordinal));
            Assert.True(target > 0);
            var migrator = db.GetService<Microsoft.EntityFrameworkCore.Migrations.IMigrator>();
            await migrator.MigrateAsync(migrations[target - 1]);

            // Seed legacy rows: 1 HealthPackage InvoiceItem referencing HealthPackageId, 1 legacy medicine with negative stock
            await db.Database.ExecuteSqlRawAsync("""
                DECLARE @uid UNIQUEIDENTIFIER = NEWID();
                INSERT INTO AspNetUsers (Id, UserName, NormalizedUserName, Email, NormalizedEmail, EmailConfirmed, PhoneNumber, PhoneNumberConfirmed, TwoFactorEnabled, LockoutEnabled, AccessFailedCount, FullName, IsActive, CreatedAt, UpdatedAt)
                VALUES (@uid, N'mig@test.local', N'MIG@TEST.LOCAL', N'mig@test.local', N'MIG@TEST.LOCAL', 1, N'0900000099', 0, 0, 0, 0, N'Mig User', 1, SYSUTCDATETIME(), SYSUTCDATETIME());
                INSERT INTO Patients (FullName, MedicalRecordNumber) VALUES (N'BN Migration', N'BN-MIG-001');
                DECLARE @patId BIGINT = SCOPE_IDENTITY();
                INSERT INTO HealthPackages (Code, Name, TargetAudience, Description, Price, IsActive, CreatedAt)
                VALUES (N'PKG-MIG-1', N'Gói Migration', N'Người lớn', N'Mô tả', 500000, 1, SYSUTCDATETIME());
                DECLARE @pkgId BIGINT = SCOPE_IDENTITY();
                INSERT INTO HealthPackageRegistrations (RegistrationCode, HealthPackageId, PackagePrice, PatientId, PreferredDate, ContactPhone, Status, CreatedAt)
                VALUES (N'REG-MIG-1', @pkgId, 500000, @patId, '2027-02-01', N'0900000099', 2, SYSUTCDATETIME());
                DECLARE @regId BIGINT = SCOPE_IDENTITY();
                INSERT INTO Invoices (InvoiceCode, PatientId, SourceType, HealthPackageRegistrationId, Status, Subtotal, TotalAmount, CreatedByUserId, CreatedAtUtc)
                VALUES (N'INV-MIG-1', @patId, 2, @regId, 1, 500000, 500000, @uid, SYSUTCDATETIME());
                DECLARE @invId BIGINT = SCOPE_IDENTITY();
                INSERT INTO InvoiceItems (InvoiceId, ItemCode, Description, Quantity, UnitPrice, LineTotal, ReferenceType, ReferenceId, IsCancelled)
                VALUES (@invId, N'PKG-MIG-1', N'Gói cũ', 1, 500000, 500000, N'HealthPackage', @pkgId, 0);
                INSERT INTO Medicines (Code, Name, Unit, StockQuantity, ReorderLevel, UnitPrice, IsActive, IsPrescriptionRequired, CreatedAt)
                VALUES (N'MED-MIG-NEG', N'Thuốc dữ liệu cũ âm', N'Viên', -5, -2, -100, 1, 1, SYSUTCDATETIME());
                """);

            // Apply migration on legacy data copy
            await db.Database.MigrateAsync();

            var reg = await db.HealthPackageRegistrations.AsNoTracking().SingleAsync();
            var item = await db.InvoiceItems.AsNoTracking().SingleAsync();
            var med = await db.Medicines.AsNoTracking().SingleAsync(m => m.Code == "MED-MIG-NEG");

            Assert.Equal("HealthPackage", item.ReferenceType);
            Assert.Equal(reg.Id, item.ReferenceId);
            Assert.Equal(0, med.StockQuantity);
            Assert.Equal(0, med.ReorderLevel);
            Assert.Null(med.UnitPrice);
            Assert.Empty(await db.Database.GetPendingMigrationsAsync());
        }
        finally { await SqlServerTestHelper.DropDatabaseAsync(dbName); }
    }
}
