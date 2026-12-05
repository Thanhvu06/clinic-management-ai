using ClinicManagement.Application.Common.Interfaces;
using ClinicManagement.Domain.Entities;
using ClinicManagement.Domain.Enums;
using ClinicManagement.Infrastructure.AI.Planning;
using ClinicManagement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static ClinicManagement.IntegrationTests.CopilotWaveBTestData;

namespace ClinicManagement.IntegrationTests;

public sealed class StaffRevenueEmptyPreviousPeriodTests(CustomWebApplicationFactory factory)
    : IntegrationTestBase(factory), IClassFixture<CustomWebApplicationFactory>
{
    [Theory]
    [InlineData("2026-11-30", "2026-12-06", "2026-11-23", "2026-11-29", "Tuần trước")]
    [InlineData("2026-12-01", "2026-12-31", "2026-11-01", "2026-11-30", "Tháng trước")]
    [InlineData("2026-10-01", "2026-12-31", "2026-07-01", "2026-09-30", "Quý trước")]
    public void Empty_previous_week_month_or_quarter_is_named_with_the_data_start(
        string from, string to, string previousFrom, string previousTo, string name)
    {
        var current = new StaffCopilotPeriod(DateOnly.Parse(from), DateOnly.Parse(to));
        var previous = new StaffCopilotPeriod(DateOnly.Parse(previousFrom), DateOnly.Parse(previousTo));
        Assert.Equal($"{name} chưa có dữ liệu để so sánh (dữ liệu bắt đầu từ 03/12/2026)",
            StaffPeriodComparison.NoPreviousDataNote(new DateOnly(2026, 12, 3), previous.To, current, previous));
        Assert.Equal($"{name} chưa có dữ liệu để so sánh", StaffPeriodComparison.NoPreviousDataNote(null, previous.To, current, previous));
        Assert.Null(StaffPeriodComparison.NoPreviousDataNote(previous.To, previous.To, current, previous));
        Assert.Equal("Kỳ so sánh chưa có dữ liệu để so sánh (dữ liệu bắt đầu từ 03/12/2026)", StaffPeriodComparison.NoPreviousDataNote(
            new DateOnly(2026, 12, 3), previous.To, current, new StaffCopilotPeriod(previous.From.AddYears(-1), previous.To.AddYears(-1))));
    }

    [Theory]
    [InlineData("Doanh thu tuần này so với tuần trước", "Tuần trước")]
    [InlineData("Doanh thu tháng này so với tháng trước", "Tháng trước")]
    [InlineData("Doanh thu quý này so với quý trước", "Quý trước")]
    public async Task Admin_comparison_without_previous_data_shows_no_zero_baseline_or_percentage(string question, string name)
    {
        var today = await SeedTodayPaymentOnlyAsync();
        var reply = await AiFollowUpContextTests.CopilotTurnAsync(
            await CreateAuthenticatedClientAsync("admin@test.com"), $"sess_{Guid.NewGuid():N}", question);

        var message = Message(reply);
        Assert.Contains($"{name} chưa có dữ liệu để so sánh (dữ liệu bắt đầu từ {today:dd/MM/yyyy})", message);
        Assert.DoesNotContain("bằng 0", message);
        Assert.DoesNotContain(": 0 ₫", message);
        Assert.DoesNotContain("%", message);
        var table = Table(Lookup(reply), "So sánh doanh thu")!.Value;
        foreach (var label in new[] { "Doanh thu", "Giao dịch" })
        {
            var row = Row(table, label);
            Assert.Equal(["Chưa có dữ liệu", "—", "—"], row[2..5]);
            Assert.DoesNotContain(row, cell => cell.Contains('%') || cell.Contains("bằng 0"));
        }
    }

    private async Task<DateOnly> SeedTodayPaymentOnlyAsync()
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var clock = scope.ServiceProvider.GetRequiredService<IDateTimeProvider>();
        if (!await db.Payments.AnyAsync())
        {
            var facilityId = await db.StaffFacilityAssignments.Where(a => a.UserId == DoctorId && a.IsActive).Select(a => a.FacilityId).FirstAsync();
            var appointment = new Appointment
            {
                AppointmentCode = $"A-{Guid.NewGuid():N}"[..18], FacilityId = facilityId, PatientId = Patient1EntityId, DoctorId = DoctorEntityId,
                SpecialtyId = SpecialtyEntityId, AppointmentSlotId = SlotEntityId, AppointmentDate = clock.VietnamToday,
                StartTime = new(8, 0), EndTime = new(8, 30), Status = AppointmentStatus.Completed
            };
            db.Appointments.Add(appointment);
            await db.SaveChangesAsync();
            var invoice = new Invoice
            {
                InvoiceCode = $"I-{Guid.NewGuid():N}"[..18], PatientId = Patient1EntityId, AppointmentId = appointment.Id, Status = InvoiceStatus.Paid,
                Subtotal = 150000m, TotalAmount = 150000m, PaidAtUtc = clock.UtcNow, CreatedByUserId = ReceptionistId, CreatedAtUtc = clock.UtcNow
            };
            db.Invoices.Add(invoice);
            await db.SaveChangesAsync();
            db.Payments.Add(new Payment
            {
                InvoiceId = invoice.Id, PaymentCode = $"P-{Guid.NewGuid():N}"[..18], Amount = 150000m, Status = PaymentStatus.Succeeded,
                Method = PaymentMethod.Cash, ReceivedAtUtc = clock.UtcNow, ReceivedByUserId = ReceptionistId
            });
            await db.SaveChangesAsync();
        }
        Assert.Equal(clock.VietnamToday, DateOnly.FromDateTime(clock.ConvertUtcToVietnam(await db.Payments.MinAsync(p => p.ReceivedAtUtc))));
        return clock.VietnamToday;
    }
}
