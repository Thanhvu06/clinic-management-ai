using System.Net.Http.Json;
using System.Text.Json;
using ClinicManagement.Application.Common.Interfaces;
using ClinicManagement.Domain.Entities;
using ClinicManagement.Domain.Enums;
using ClinicManagement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ClinicManagement.IntegrationTests;

public sealed class StaffCopilotFilterTests(CustomWebApplicationFactory factory) : IntegrationTestBase(factory)
{
    [Fact]
    public async Task Doctor_afternoon_filters_appointments_and_walk_ins_using_Vietnam_time()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var clock = scope.ServiceProvider.GetRequiredService<IDateTimeProvider>();
        var day = clock.VietnamToday;
        var facility = await FacilityAsync(db, DoctorId);
        var morning = AppointmentAt(facility, day, new(8, 1), AppointmentStatus.Confirmed);
        var afternoon = AppointmentAt(facility, day, new(12, 0), AppointmentStatus.Confirmed);
        var evening = AppointmentAt(facility, day, new(18, 0), AppointmentStatus.Confirmed);
        var department = await db.Departments.FirstAsync(item => item.FacilityId == facility);
        var walkIn = new PatientVisit
        {
            VisitCode = Code("VIS"), PatientId = Patient2EntityId, FacilityId = facility,
            DepartmentId = department.Id, AssignedDoctorId = DoctorEntityId, VisitDate = day, QueueNumber = 204,
            CreatedByUserId = ReceptionistId, CheckedInAtUtc = clock.ConvertVietnamToUtc(day.ToDateTime(new(13, 30)))
        };
        db.AddRange(morning, afternoon, evening, walkIn);
        await db.SaveChangesAsync();

        using var doctor = await CreateAuthenticatedClientAsync("doc@test.com");
        var reply = await ChatAsync(doctor, "Chiều nay tôi khám cho những bệnh nhân nào?");
        Assert.Equal("doctor.list_cases_by_date", Tool(reply));
        var data = StaffCard(reply).GetRawText();
        Assert.Contains(afternoon.AppointmentCode, data);
        Assert.Contains(walkIn.VisitCode, data);
        Assert.DoesNotContain(morning.AppointmentCode, data);
        Assert.DoesNotContain(evening.AppointmentCode, data);
    }

    [Fact]
    public async Task Reception_unarrived_requires_a_confirmed_appointment_without_a_visit()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var day = scope.ServiceProvider.GetRequiredService<IDateTimeProvider>().VietnamToday;
        var facility = await FacilityAsync(db, ReceptionistId);
        var department = await db.Departments.FirstAsync(item => item.FacilityId == facility);
        var unarrived = AppointmentAt(facility, day, new(8, 2), AppointmentStatus.Confirmed);
        var cancelled = AppointmentAt(facility, day, new(8, 3), AppointmentStatus.Cancelled);
        var arrived = AppointmentAt(facility, day, new(8, 4), AppointmentStatus.Confirmed);
        arrived.PatientVisit = new PatientVisit
        {
            VisitCode = Code("VIS"), PatientId = Patient1EntityId, FacilityId = facility,
            DepartmentId = department.Id, AssignedDoctorId = DoctorEntityId, VisitDate = day, QueueNumber = 205,
            CreatedByUserId = ReceptionistId, ArrivalType = VisitArrivalType.Scheduled
        };
        db.AddRange(unarrived, cancelled, arrived);
        await db.SaveChangesAsync();

        using var reception = await CreateAuthenticatedClientAsync("rec@test.com");
        var reply = await ChatAsync(reception, "Danh sách khách hẹn hôm nay vẫn chưa có mặt");
        Assert.Equal("reception.list_appointments_by_date", Tool(reply));
        var data = StaffCard(reply).GetRawText();
        Assert.Contains(unarrived.AppointmentCode, data);
        Assert.DoesNotContain(cancelled.AppointmentCode, data);
        Assert.DoesNotContain(arrived.AppointmentCode, data);
    }

    [Theory]
    [InlineData("Đối chiếu doanh thu quý hiện tại và quý trước")]
    [InlineData("doanh thu quy nay va quy truoc chenh lech bao nhieu")]
    public async Task Admin_compares_the_named_quarters(string question)
    {
        using var scope = factory.Services.CreateScope();
        var today = scope.ServiceProvider.GetRequiredService<IDateTimeProvider>().VietnamToday;
        var quarterStart = new DateOnly(today.Year, (today.Month - 1) / 3 * 3 + 1, 1);
        using var admin = await CreateAuthenticatedClientAsync("admin@test.com");
        var reply = await ChatAsync(admin, question);
        Assert.Equal("admin.compare_revenue", Tool(reply));
        var table = StaffCard(reply).GetProperty("tables")[0];
        Assert.Equal("So sánh doanh thu", table.GetProperty("title").GetString());
        var previous = quarterStart.AddMonths(-3);
        Assert.Contains(table.GetProperty("columns").EnumerateArray(),
            column => column.GetString()!.Contains($"{previous:dd/MM}", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Admin_booking_ranking_does_not_reuse_the_previous_revenue_topic()
    {
        using var admin = await CreateAuthenticatedClientAsync("admin@test.com");
        var session = $"sess_{Guid.NewGuid():N}";
        var revenue = await ChatAsync(admin, "Đối chiếu doanh thu quý hiện tại và quý trước", session);
        Assert.Equal("admin.compare_revenue", Tool(revenue));
        var ranking = await ChatAsync(admin, "Tuần tới chuyên khoa nào được đặt nhiều nhất?", session);
        Assert.Equal("admin.department_occupancy", Tool(ranking));
    }

    [Theory]
    [InlineData("doc@test.com", "Trong tuần, bệnh nào tôi gặp nhiều nhất?", "doctor.period_stats")]
    [InlineData("admin@test.com", "Thứ tư tuần tới, bác sĩ nào xin nghỉ?", "admin.list_leaves_by_date")]
    public async Task Staff_frequent_diagnoses_and_leave_questions_keep_their_period_tool(string actor, string question, string tool)
    {
        using var client = await CreateAuthenticatedClientAsync(actor);
        var reply = await ChatAsync(client, question);
        Assert.Equal(tool, Tool(reply));
        Assert.Equal(JsonValueKind.Array, StaffCard(reply).GetProperty("tables").ValueKind);
    }

    private static Task<long> FacilityAsync(AppDbContext db, Guid user) =>
        db.StaffFacilityAssignments.Where(item => item.UserId == user && item.IsActive)
            .Select(item => item.FacilityId).FirstAsync();

    private static Appointment AppointmentAt(long facility, DateOnly day, TimeOnly time, AppointmentStatus status) =>
        new()
        {
            AppointmentCode = Code("APT"), FacilityId = facility, DoctorId = DoctorEntityId,
            SpecialtyId = SpecialtyEntityId, PatientId = Patient1EntityId, AppointmentDate = day,
            StartTime = time, EndTime = time.AddMinutes(10), Status = status,
            AppointmentSlot = new AppointmentSlot
            {
                DoctorId = DoctorEntityId, SlotDate = day, StartTime = time, EndTime = time.AddMinutes(10)
            }
        };

    private static string Code(string prefix) => $"{prefix}-{Guid.NewGuid():N}"[..20];

    private static async Task<JsonElement> ChatAsync(HttpClient client, string message, string? sessionId = null)
    {
        using var response = await client.PostAsJsonAsync("/api/v1/ai/copilot/chat", new { message, sessionId });
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.GetProperty("data").Clone();
    }

    private static string? Tool(JsonElement reply) => Assert.Single(reply.GetProperty("executedToolNames").EnumerateArray()).GetString();

    private static JsonElement StaffCard(JsonElement reply) => Assert.Single(reply.GetProperty("cards").EnumerateArray(),
        card => card.GetProperty("type").GetString() == "staff_lookup").GetProperty("data");
}
