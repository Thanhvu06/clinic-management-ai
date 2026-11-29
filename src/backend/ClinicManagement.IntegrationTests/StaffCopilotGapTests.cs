using System.Net.Http.Json;
using System.Text.Json;
using ClinicManagement.Application.Common.Interfaces;
using ClinicManagement.Domain.Entities;
using ClinicManagement.Domain.Enums;
using ClinicManagement.Infrastructure.AI.Planning;
using ClinicManagement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ClinicManagement.IntegrationTests;

[Collection(AiPhase12AcceptanceCollection.Name)]
public sealed class StaffCopilotGapTests(CustomWebApplicationFactory factory) : IntegrationTestBase(factory)
{
    [Theory]
    [InlineData("tháng 12", "2025-12-01", "2025-12-31")]
    [InlineData("quý này", "2026-10-01", "2026-11-29")]
    [InlineData("hôm kia", "2026-11-27", "2026-11-27")]
    [InlineData("thứ 2 tuần này", "2026-11-23", "2026-11-23")]
    [InlineData("ngày 24/11", "2026-11-24", "2026-11-24")]
    public void Resolves_staff_periods(string query, string from, string to)
    {
        var period = Assert.IsType<StaffCopilotPeriod>(StaffCopilotPeriod.Parse(query, new DateOnly(2026, 11, 29),
            usePreviousYearForFutureMonth: true));
        Assert.Equal(DateOnly.Parse(from), period.From);
        Assert.Equal(DateOnly.Parse(to), period.To);
    }

    [Fact]
    public async Task Admin_compares_successful_payments_between_reporting_months()
    {
        await using var scope = Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var clock = scope.ServiceProvider.GetRequiredService<IDateTimeProvider>();
        var facility = await FacilityAsync(db);
        var invoice = new Invoice
        {
            InvoiceCode = Guid.NewGuid().ToString("N"), PatientId = Patient1EntityId, CreatedByUserId = ReceptionistId,
            PatientVisit = new PatientVisit
            {
                VisitCode = Guid.NewGuid().ToString("N"), PatientId = Patient1EntityId, FacilityId = facility.FacilityId,
                DepartmentId = facility.DepartmentId!.Value, VisitDate = new DateOnly(2024, 1, 10), CreatedByUserId = ReceptionistId
            }
        };
        db.Invoices.Add(invoice);
        await db.SaveChangesAsync();
        db.Payments.AddRange(
            Payment(invoice.Id, new DateOnly(2024, 2, 12), 200_000m, PaymentStatus.Succeeded),
            Payment(invoice.Id, new DateOnly(2024, 1, 10), 100_000m, PaymentStatus.Succeeded),
            Payment(invoice.Id, new DateOnly(2024, 2, 12), 999_000m, PaymentStatus.Voided));
        await db.SaveChangesAsync();

        var admin = await CreateAuthenticatedClientAsync("admin@test.com");
        var response = await ChatAsync(admin, "So sánh doanh thu tháng 2/2024 với tháng 1/2024");
        var table = Table(response, "So sánh doanh thu");
        Assert.Contains("29/02/2024", table.GetRawText());
        Assert.Contains("200.000", table.GetRawText());
        Assert.Contains("100%", table.GetRawText());
        Assert.DoesNotContain("999.000", table.GetRawText());

        Payment Payment(long id, DateOnly date, decimal amount, PaymentStatus status) => new()
        {
            InvoiceId = id, Amount = amount, Status = status, PaymentCode = Guid.NewGuid().ToString("N"),
            ReceivedAtUtc = clock.ConvertVietnamToUtc(date.ToDateTime(new TimeOnly(10, 0))),
            ReceivedByUserId = ReceptionistId
        };
    }

    [Fact]
    public async Task Reception_sees_pending_deadlines_and_the_actual_patient_search_scope()
    {
        await using var scope = Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var today = scope.ServiceProvider.GetRequiredService<IDateTimeProvider>().VietnamToday;
        var facility = await FacilityAsync(db);
        var patient = new Patient { FullName = "Bệnh nhân Kiểm tra Phạm vi", MedicalRecordNumber = Guid.NewGuid().ToString("N"), PrimaryFacilityId = facility.FacilityId };
        db.Patients.Add(patient);
        await db.SaveChangesAsync();
        foreach (var day in new[] { today.AddDays(-1), today })
        {
            var start = new TimeOnly(15, 27);
            var slot = new AppointmentSlot { DoctorId = DoctorEntityId, SlotDate = day, StartTime = start, EndTime = start.AddMinutes(30) };
            db.Appointments.Add(new Appointment
            {
                AppointmentCode = Guid.NewGuid().ToString("N"), PatientId = patient.Id, DoctorId = DoctorEntityId,
                FacilityId = facility.FacilityId, SpecialtyId = SpecialtyEntityId, AppointmentSlot = slot, AppointmentDate = day,
                StartTime = start, EndTime = start.AddMinutes(30), Status = AppointmentStatus.Pending
            });
        }
        await db.SaveChangesAsync();

        var reception = await CreateAuthenticatedClientAsync("rec@test.com");
        var pending = await ChatAsync(reception, $"Từ {today.AddDays(-1):dd/MM/yyyy} đến {today:dd/MM/yyyy} còn mấy lịch chờ xác nhận?");
        var matchingRows = Table(pending, "Lịch hẹn").GetProperty("rows").EnumerateArray()
            .Where(r => r.GetProperty("cells").EnumerateArray().Any(c => c.GetString() == patient.FullName)).ToArray();
        Assert.Equal(2, matchingRows.Length);
        Assert.Equal(today.ToString("yyyy-MM-dd"), matchingRows[0].GetProperty("cells")[0].GetString());
        Assert.Contains("15:27", matchingRows[0].GetRawText());

        var history = await ChatAsync(reception, $"Tìm lịch hẹn của bệnh nhân {patient.FullName}");
        Assert.StartsWith($"Tất cả lịch hẹn của {patient.FullName}", history.GetProperty("message").GetString());
        Assert.Equal(2, Table(history, "Lịch hẹn").GetProperty("rows").GetArrayLength());
    }

    [Fact]
    public async Task Assigned_doctor_sees_case_details_and_past_cases_and_admin_sees_open_time()
    {
        await using var scope = Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var clock = scope.ServiceProvider.GetRequiredService<IDateTimeProvider>();
        var facility = await FacilityAsync(db);
        var date = clock.VietnamToday.AddDays(-2);
        var visit = new PatientVisit
        {
            VisitCode = Guid.NewGuid().ToString("N"), ShortCode = "LK6543210", PatientId = Patient1EntityId,
            FacilityId = facility.FacilityId, DepartmentId = facility.DepartmentId!.Value, VisitDate = date,
            AssignedDoctorId = DoctorEntityId, CreatedByUserId = ReceptionistId, Status = VisitStatus.InConsultation,
            CheckedInAtUtc = clock.ConvertVietnamToUtc(date.ToDateTime(new TimeOnly(9, 13))), ChiefComplaint = "Triệu chứng kiểm thử",
            VisitSummary = new VisitSummary { DoctorId = DoctorEntityId, Diagnosis = "Chẩn đoán mẫu" },
            VitalSigns = new AppointmentVitalSigns { HeartRate = 76, RecordedByUserId = DoctorId }
        };
        db.PatientVisits.Add(visit);
        await db.SaveChangesAsync();

        var doctor = await CreateAuthenticatedClientAsync("doc@test.com");
        var details = await ChatAsync(doctor, "Cho tôi tóm tắt ca mã LK6543210");
        Assert.Contains("76", Table(details, "Sinh hiệu").GetRawText());
        Assert.True(Table(details, "Chỉ định").TryGetProperty("rows", out _));
        Assert.True(Table(details, "Đơn thuốc").TryGetProperty("rows", out _));
        var other = await CreateAuthenticatedClientAsync("doc2@test.com");
        var denial = await ChatAsync(other, "Cho tôi tóm tắt ca mã LK6543210");
        Assert.DoesNotContain("76", denial.GetProperty("message").GetString());
        Assert.DoesNotContain(denial.GetProperty("cards").EnumerateArray(), c => c.GetProperty("type").GetString() == "staff_lookup");

        var past = await ChatAsync(doctor, "Hôm kia tôi khám những bệnh nhân nào?");
        Assert.Contains(visit.ShortCode, Table(past, "Ca khám").GetRawText());
        Assert.Contains("09:13", Table(past, "Ca khám").GetRawText());
        var admin = await CreateAuthenticatedClientAsync("admin@test.com");
        var open = await ChatAsync(admin, "Có mấy ca khám đang mở từ hôm kia đến hôm nay?");
        Assert.Contains(visit.ShortCode, Table(open, "Lượt khám đang mở").GetRawText());
        Assert.Contains("09:13", Table(open, "Lượt khám đang mở").GetRawText());
    }

    private static async Task<JsonElement> ChatAsync(HttpClient client, string message)
    {
        var response = await client.PostAsJsonAsync("/api/v1/ai/copilot/chat", new { message });
        var raw = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, raw);
        using var json = JsonDocument.Parse(raw);
        return json.RootElement.GetProperty("data").Clone();
    }

    private static JsonElement Table(JsonElement response, string title)
    {
        var card = response.GetProperty("cards").EnumerateArray().SingleOrDefault(c => c.GetProperty("type").GetString() == "staff_lookup");
        Assert.True(card.ValueKind == JsonValueKind.Object, response.GetProperty("message").GetString());
        return Assert.Single(card.GetProperty("data").GetProperty("tables").EnumerateArray(), t => t.GetProperty("title").GetString() == title);
    }

    private static Task<StaffFacilityAssignment> FacilityAsync(AppDbContext db) =>
        db.StaffFacilityAssignments.FirstAsync(a => a.UserId == DoctorId && a.IsActive);
}
