using ClinicManagement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ClinicManagement.IntegrationTests;

public sealed class HealthPackagePriceSnapshotMigrationTests
{
    [Fact]
    public async Task Migration_backfills_existing_registrations_with_the_current_package_price()
    {
        Assert.True(await SqlServerTestHelper.IsSqlServerAvailableAsync());
        var database = $"ClinicPkgSnapshot_{Guid.NewGuid():N}";
        await SqlServerTestHelper.CreateDatabaseAsync(database);
        try
        {
            var options = SqlServerTestHelper.CreateSqlServerOptions(SqlServerTestHelper.GetTestDatabaseConnectionString(database));
            await using var db = new AppDbContext(options);
            var migrations = db.Database.GetMigrations().ToArray();
            var target = Array.FindIndex(migrations, m => m.EndsWith("_AddHealthPackageRegistrationPriceSnapshot", StringComparison.Ordinal));
            Assert.True(target > 0);
            var migrator = db.GetService<IMigrator>();
            await migrator.MigrateAsync(migrations[target - 1]);

            await db.Database.ExecuteSqlRawAsync("""
                INSERT INTO Patients (FullName, MedicalRecordNumber) VALUES (N'Bệnh nhân cũ', N'BN-2026-009001');
                INSERT INTO HealthPackages (Code, Name, TargetAudience, Description, Price, IsActive, CreatedAt)
                VALUES (N'PKG-OLD-A', N'Gói A', N'Người lớn', N'Mô tả', 1250000, 1, SYSUTCDATETIME()),
                       (N'PKG-OLD-B', N'Gói B', N'Người lớn', N'Mô tả', 480000.50, 1, SYSUTCDATETIME());
                INSERT INTO HealthPackageRegistrations (RegistrationCode, HealthPackageId, PatientId, PreferredDate, ContactPhone, Status, CreatedAt)
                SELECT N'REG-OLD-' + p.Code, p.Id, pt.Id, '2026-12-01', N'0900000000', 1, SYSUTCDATETIME()
                FROM HealthPackages p CROSS JOIN Patients pt;
                """);

            await db.Database.MigrateAsync();

            var registrations = await db.HealthPackageRegistrations.AsNoTracking().Include(r => r.HealthPackage).ToListAsync();
            Assert.Equal(2, registrations.Count);
            Assert.All(registrations, r => Assert.Equal(r.HealthPackage.Price, r.PackagePrice));
            Assert.Contains(registrations, r => r.PackagePrice == 480000.50m);
            Assert.Empty(await db.Database.GetPendingMigrationsAsync());
        }
        finally { await SqlServerTestHelper.DropDatabaseAsync(database); }
    }
}
