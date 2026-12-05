using ClinicManagement.Application.Common.Interfaces;
using ClinicManagement.Domain.Entities;
using ClinicManagement.Domain.Enums;
using ClinicManagement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static ClinicManagement.IntegrationTests.CopilotWaveBTestData;

namespace ClinicManagement.IntegrationTests;

public sealed class StaffRevenuePackageDepartmentTests(CustomWebApplicationFactory factory)
    : IntegrationTestBase(factory), IClassFixture<CustomWebApplicationFactory>
{
    [Fact]
    public async Task Package_invoice_with_a_visit_is_counted_under_the_visit_department()
    {
        var department = await SeedPackagePaymentAsync(new DateOnly(2013, 3, 12), withVisit: true);

        var rows = await RevenueRowsAsync("Doanh thu theo khoa từ 01/03/2013 đến 31/03/2013");

        Assert.Equal([[department, "350.000 ₫", "1"]], rows);
    }

    [Fact]
    public async Task Package_invoice_without_a_visit_stays_under_unknown_department()
    {
        await SeedPackagePaymentAsync(new DateOnly(2013, 4, 12), withVisit: false);

        var rows = await RevenueRowsAsync("Doanh thu theo khoa từ 01/04/2013 đến 30/04/2013");

        Assert.Equal([["Chưa xác định khoa", "350.000 ₫", "1"]], rows);
    }

    private async Task<string[][]> RevenueRowsAsync(string question)
    {
        var reply = await AiFollowUpContextTests.CopilotTurnAsync(
            await CreateAuthenticatedClientAsync("admin@test.com"), $"sess_{Guid.NewGuid():N}", question);
        return Rows(Table(Lookup(reply), "Doanh thu theo khoa")!.Value);
    }

    private async Task<string> SeedPackagePaymentAsync(DateOnly day, bool withVisit)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var clock = scope.ServiceProvider.GetRequiredService<IDateTimeProvider>();
        var facility = await FacilityAsync(db);
        var patient = await PatientAsync(db, facility, $"Người bệnh gói khám {day:MM/yyyy}");
        var package = new HealthPackage
        {
            Code = Code("PKG"), Name = "Gói khám kiểm thử", TargetAudience = "Người lớn", Description = "Gói kiểm thử", Price = 350000m
        };
        db.HealthPackages.Add(package);
        await db.SaveChangesAsync();
        var registration = new HealthPackageRegistration
        {
            RegistrationCode = Code("REG"), HealthPackageId = package.Id, PatientId = patient.Id, PreferredDate = day,
            ContactPhone = "0900000000", Status = HealthPackageRegistrationStatus.Confirmed
        };
        db.HealthPackageRegistrations.Add(registration);
        await db.SaveChangesAsync();
        var department = "Chưa xác định khoa";
        if (withVisit)
        {
            var visit = await VisitAsync(db, facility, patient.Id, day, VisitStatus.Completed, DoctorEntityId);
            visit.HealthPackageRegistrationId = registration.Id;
            await db.SaveChangesAsync();
            department = await db.Departments.Where(d => d.Id == visit.DepartmentId).Select(d => d.Name).SingleAsync();
        }
        var paidAt = clock.ConvertVietnamToUtc(day.ToDateTime(new TimeOnly(9, 0)));
        var invoice = new Invoice
        {
            InvoiceCode = Code("INV"), PatientId = patient.Id, SourceType = InvoiceSourceType.HealthPackageRegistration,
            HealthPackageRegistrationId = registration.Id, Status = InvoiceStatus.Paid, Subtotal = 350000m, TotalAmount = 350000m,
            PaidAtUtc = paidAt, CreatedByUserId = ReceptionistId, CreatedAtUtc = paidAt
        };
        db.Invoices.Add(invoice);
        await db.SaveChangesAsync();
        db.Payments.Add(new Payment
        {
            InvoiceId = invoice.Id, PaymentCode = Code("PAY"), Amount = 350000m, Status = PaymentStatus.Succeeded,
            Method = PaymentMethod.Cash, ReceivedAtUtc = paidAt, ReceivedByUserId = ReceptionistId
        });
        await db.SaveChangesAsync();
        return department;
    }
}
