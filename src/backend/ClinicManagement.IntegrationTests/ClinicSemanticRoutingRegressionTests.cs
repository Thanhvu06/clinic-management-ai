using System.Net.Http.Json;
using System.Text.Json;
using ClinicManagement.Application.AI.DTOs;
using ClinicManagement.Application.AI.Tools;
using ClinicManagement.Application.Common.Interfaces;
using ClinicManagement.Domain.Entities;
using ClinicManagement.Domain.Enums;
using ClinicManagement.Infrastructure.AI.Planning;
using ClinicManagement.Infrastructure.AI.Semantic;
using ClinicManagement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ClinicManagement.IntegrationTests;

[Collection(AiPhase12AcceptanceCollection.Name)]
public sealed class ClinicSemanticRoutingRegressionTests(CustomWebApplicationFactory factory) : IntegrationTestBase(factory)
{
    [Theory]
    [InlineData("SP07", "Đầu gối đau khi leo cầu thang đã 2 tuần")]
    [InlineData("SP07", "Gần nửa tháng nay đau gối lúc bước lên bậc")]
    [InlineData("SP07", "dau o dau goi luc dung day")]
    [InlineData("SP07", "Đầu gối bên trái đau khi đứng lên")]
    [InlineData("SP07", "Mỗi lần ngồi xổm đứng dậy là khớp gối đau")]
    [InlineData("SP07", "dau khop goi khi leo doc")]
    [InlineData("SP10", "Mắt đỏ, cộm, chảy nước mắt từ sáng")]
    [InlineData("SP10", "Cộm mắt mỗi lần chớp từ hôm qua")]
    [InlineData("SP10", "mat do va chay nuoc mat ca buoi")]
    [InlineData("SP10", "Mắt cộm như dính bụi cả chiều")]
    [InlineData("SP10", "Hai mắt cộm rát, đỏ lên từ chiều qua")]
    public async Task Symptoms_return_the_enabled_specialty(string code, string question)
    {
        using var patient = await CreateAuthenticatedClientAsync("pat1@test.com");
        var reply = await PatientChat(patient, question);
        Assert.Contains(reply.SpecialtySuggestions, s => s.SpecialtyCode == code);
    }

    [Theory]
    [InlineData("Đơn thuốc gần nhất của tôi có những thuốc gì?", "Đơn thuốc đó gồm những thuốc gì, uống thế nào?")]
    [InlineData("Cho tôi xem toa thuốc mới nhất", "Toa ấy gồm những loại nào?")]
    [InlineData("Bản đơn thuốc mới nhất của mình có gì?", "Đơn đó bác sĩ nào kê?")]
    [InlineData("don thuoc gan nhat cua minh", "toa thuoc vua xem co nhung gi")]
    [InlineData("Cho tôi coi đơn thuốc gần đây nhất", "Bác sĩ dặn dùng đơn đó thế nào?")]
    [InlineData("Toa thuốc lần khám gần nhất gồm những gì?", "Toa đó uống mấy lần một ngày?")]
    [InlineData("Xem giúp tôi đơn thuốc mới nhất", "Đơn vừa xem có thuốc nào?")]
    [InlineData("cho minh xem don thuoc gan day nhat", "don do bac si dan uong sao")]
    public async Task Prescription_details_and_follow_up_are_bound_to_the_same_owned_record(string question, string followUp)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var clock = scope.ServiceProvider.GetRequiredService<IDateTimeProvider>();
        var now = clock.UtcNow;
        var medicine = new Medicine { Name = "Thuốc mẫu Dược liệu", Strength = "25 mg", Code = Unique("MED"), Unit = "Viên" };
        Prescription Create(long patient, DateTime date, string? notes = null) => new()
        {
            PatientId = patient, DoctorId = DoctorEntityId, CreatedAt = date, Status = PrescriptionStatus.Issued, Notes = notes,
            Items = [new() { Medicine = medicine, Quantity = 9, Dosage = "Một viên", Frequency = "Buổi tối", Instructions = "Sau bữa ăn" }]
        };
        var original = Create(Patient1EntityId, now.AddDays(10));
        db.Prescriptions.AddRange(original, Create(Patient2EntityId, now.AddDays(20), "Bản ghi riêng"));
        await db.SaveChangesAsync();
        try
        {
            using var patient = await CreateAuthenticatedClientAsync("pat1@test.com");
            var first = await PatientChat(patient, question);
            Assert.All(new[] { "Thuốc mẫu Dược liệu", "25 mg", "9", "Sau bữa ăn", "Bác sĩ", "Ngày kê" },
                expected => Assert.Contains(expected, first.Message));
            var newer = Create(Patient1EntityId, now.AddDays(11));
            db.Prescriptions.Add(newer);
            await db.SaveChangesAsync();
            var second = await PatientChat(patient, followUp, first.SessionId, [new() { Role = "user", Content = question }]);
            Assert.Equal("FollowUpPatientRecordResolved", second.DialogueOutcome);
            var row = JsonSerializer.SerializeToElement(Assert.Single(second.ToolResults).Data).EnumerateArray().Single();
            Assert.Equal(original.Id, row.GetProperty("id").GetInt64());
        }
        finally
        {
            await db.Prescriptions.Where(p => p.Items.Any(i => i.MedicineId == medicine.Id)).ExecuteDeleteAsync();
            await db.Medicines.Where(m => m.Id == medicine.Id).ExecuteDeleteAsync();
        }
    }

    [Theory]
    [InlineData("Hôm nay tôi có những bệnh nhân nào?", "doctor.list_cases_by_date")]
    [InlineData("Hôm nay tôi có người bệnh nào phải gặp?", "doctor.list_cases_by_date")]
    [InlineData("Sáng nay tôi có những người bệnh nào?", "doctor.list_cases_by_date")]
    [InlineData("Cho danh sách ca khám chiều nay", "doctor.list_cases_by_date")]
    [InlineData("Lịch khám hôm nay của tôi gồm những ai?", "doctor.list_cases_by_date")]
    [InlineData("hom nay toi kham nhung benh nhan nao", "doctor.list_cases_by_date")]
    [InlineData("Tháng này tôi hay chẩn đoán bệnh gì nhất?", "doctor.period_stats")]
    [InlineData("Trong tháng tôi chẩn đoán nhóm bệnh nào nhiều nhất?", "doctor.period_stats")]
    [InlineData("Tôi thường chẩn đoán gì tuần này?", "doctor.period_stats")]
    [InlineData("Quý này chẩn đoán nào thường gặp trong các ca tôi khám?", "doctor.period_stats")]
    [InlineData("Chẩn đoán nào tôi đưa ra nhiều nhất tháng này?", "doctor.period_stats")]
    [InlineData("thang nay toi chan doan benh gi nhieu nhat", "doctor.period_stats")]
    public async Task Doctor_question_variations_select_workspace_tools(string question, string tool)
    {
        using var doctor = await CreateAuthenticatedClientAsync("doc@test.com");
        var reply = await StaffChat(doctor, question);
        Assert.Contains(tool, Tools(reply));
    }

    [Theory]
    [InlineData("Doanh thu quý này so với quý trước", "admin.compare_revenue")]
    [InlineData("So sánh doanh thu quý này với quý trước giúp tôi", "admin.compare_revenue")]
    [InlineData("Xem doanh thu quý này so với kỳ trước ra sao", "admin.compare_revenue")]
    [InlineData("doanh thu quy nay so voi ky truoc", "admin.compare_revenue")]
    [InlineData("Quý này doanh thu tăng hay giảm so với quý trước?", "admin.compare_revenue")]
    [InlineData("Bác sĩ nào nghỉ phép tuần sau?", "admin.list_leaves_by_date")]
    [InlineData("Tuần tới ai có đơn xin nghỉ?", "admin.list_leaves_by_date")]
    [InlineData("Cho tôi xem lịch nghỉ phép tháng tới", "admin.list_leaves_by_date")]
    [InlineData("Liệt kê bác sĩ nghỉ phép ngày mai", "admin.list_leaves_by_date")]
    [InlineData("Danh sách nghỉ phép của bác sĩ tuần tới", "admin.list_leaves_by_date")]
    [InlineData("bac si nao nghi tuan sau", "admin.list_leaves_by_date")]
    [InlineData("Tuần sau khoa nào đông nhất?", "admin.department_occupancy")]
    [InlineData("Tháng tới chuyên khoa nào kín lịch nhất?", "admin.department_occupancy")]
    [InlineData("Xếp hạng khoa theo tỷ lệ lấp khung giờ tuần tới", "admin.department_occupancy")]
    [InlineData("khoa nao dong nhat thang sau", "admin.department_occupancy")]
    [InlineData("Khoa nào kín lịch nhất tuần sau?", "admin.department_occupancy")]
    [InlineData("thang toi khoa nao kin lich nhat", "admin.department_occupancy")]
    [InlineData("Tháng này có bao nhiêu bệnh nhân mới?", "admin.count_new_patients")]
    [InlineData("Thống kê hồ sơ mới trong tuần này", "admin.count_new_patients")]
    [InlineData("Đếm số người bệnh mới của tháng hiện tại", "admin.count_new_patients")]
    [InlineData("So lượng hồ sơ bệnh nhân mới quý này với kỳ trước", "admin.count_new_patients")]
    [InlineData("Tuần này có bao nhiêu hồ sơ bệnh nhân mới?", "admin.count_new_patients")]
    [InlineData("Số bệnh nhân mới trong quý này là bao nhiêu?", "admin.count_new_patients")]
    [InlineData("thang nay co bao nhieu benh nhan moi", "admin.count_new_patients")]
    public async Task Admin_questions_select_a_period_tool(string question, string tool)
    {
        using var admin = await CreateAuthenticatedClientAsync("admin@test.com");
        var reply = await StaffChat(admin, question);
        Assert.Contains(tool, Tools(reply));
        Assert.Contains(reply.GetProperty("cards").EnumerateArray(), card => card.GetProperty("type").GetString() == "staff_lookup");
    }

    [Fact]
    public void Quarter_comparison_keeps_first_month_and_first_day_aligned()
    {
        var today = new DateOnly(2026, 10, 1);
        var current = StaffCopilotPeriod.Parse("quý này", today)!;
        var previous = StaffCopilotPeriod.Parse("quý trước", today)!;
        var comparison = StaffPeriodComparison.Build(current, previous, today, "quy nay");
        Assert.Equal(today, comparison.Current.To);
        Assert.Equal(new DateOnly(2026, 7, 1), comparison.Previous.To);
        Assert.Equal(new DateOnly(2026, 9, 30), comparison.FullPrevious.To);
    }

    [Fact]
    public void Similarity_uses_margin_domain_and_roles()
    {
        var routes = new[]
        {
            new EmbeddedRoute(new(AiActorRole.Patient, "known", [], false), [[1, 0, 0]]),
            new EmbeddedRoute(new(AiActorRole.Patient, "other", [], false), [[0, 1, 0]]),
            new EmbeddedRoute(new(AiActorRole.Doctor, "restricted", [], true), [[0, 0, 1]])
        };
        Assert.Equal("known", ClinicSemanticRouter.Select(routes, [1, 0, 0], AiActorRole.Patient).Route?.Name);
        Assert.Null(ClinicSemanticRouter.Select(routes, [1, 1, 0], AiActorRole.Patient).Route);
        Assert.True(ClinicSemanticRouter.Select(routes, [-1, -1, -1], AiActorRole.Patient).OutsideDomain);
        Assert.True(ClinicSemanticRouter.Select(routes, [0, 0, 1], AiActorRole.Patient).OutsideRole);
    }


    [Theory]
    [InlineData("Lịch đầu tiên là của ai, mấy giờ?", "Lịch thứ 2 ai đặt?")]
    [InlineData("Người đầu tiên đến mấy giờ?", "Người thứ hai tên gì?")]
    [InlineData("Lịch hẹn thứ nhất đứng tên ai?", "Lịch hẹn thứ hai là của ai?")]
    [InlineData("lich dau tien la cua ai", "lich thu 2 luc may gio")]
    [InlineData("Lịch đầu bảng là của bệnh nhân nào?", "Lịch thứ hai hẹn mấy giờ?")]
    [InlineData("Cho xem lịch thứ nhất", "Còn lịch thứ 2 thì sao?")]
    [InlineData("lich hen dau tien may gio", "lich hen thu hai cua ai")]
    public async Task Reception_resolves_order_as_displayed_and_rechecks_permissions(string first, string second)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var clock = scope.ServiceProvider.GetRequiredService<IDateTimeProvider>();
        var day = clock.VietnamToday.AddDays(97);
        var facility = await Facility(db);
        var one = await AddAppointment(db, facility, Patient1EntityId, day, new TimeOnly(7, 13), AppointmentStatus.Pending);
        var two = await AddAppointment(db, facility, Patient2EntityId, day, new TimeOnly(8, 14), AppointmentStatus.Pending);
        using var reception = await CreateAuthenticatedClientAsync("rec@test.com");
        var session = "sess_" + Guid.NewGuid().ToString("N");
        try
        {
            var initial = await StaffChat(reception, $"Ngày {day:dd/MM/yyyy} có bao nhiêu lịch chờ xác nhận?", session);
            Assert.Contains(one.AppointmentCode, initial.GetRawText());
            Assert.Contains(two.AppointmentCode, initial.GetRawText());
            var denied = await StaffChat(reception, "Người đầu tiên chẩn đoán gì?", session);
            Assert.Empty(Tools(denied));
            var reply = await StaffChat(reception, first, session);
            Assert.Contains(one.AppointmentCode, Message(reply));
            Assert.Contains("07:13", Message(reply));

            await StaffChat(reception, $"Lịch chờ xác nhận ngày {day:dd/MM/yyyy}", session);
            var next = await StaffChat(reception, second, session);
            Assert.Contains(two.AppointmentCode, Message(next));
        }
        finally
        {
            db.Appointments.RemoveRange(one, two);
            await db.SaveChangesAsync();
        }
    }

    [Theory]
    [InlineData("Hôm nay còn ai đặt lịch mà chưa đến?")]
    [InlineData("Cho xem lịch hẹn hôm nay khách chưa tới")]
    [InlineData("Những ai có hẹn hôm nay nhưng chưa tiếp nhận?")]
    [InlineData("hom nay ai dat hen chua thay den")]
    [InlineData("Hôm nay có bệnh nhân nào hẹn rồi mà chưa đến không?")]
    [InlineData("hom nay con lich nao chua den")]
    public async Task Reception_unarrived_excludes_cancelled_completed_and_marks_late(string question)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var clock = scope.ServiceProvider.GetRequiredService<IDateTimeProvider>();
        var day = clock.VietnamToday;
        var facility = await Facility(db);
        var due = await AddAppointment(db, facility, Patient1EntityId, day, new TimeOnly(0, 1), AppointmentStatus.Confirmed);
        var cancelled = await AddAppointment(db, facility, Patient2EntityId, day, new TimeOnly(0, 2), AppointmentStatus.Cancelled);
        var completed = await AddAppointment(db, facility, Patient2EntityId, day, new TimeOnly(0, 3), AppointmentStatus.Completed);
        try
        {
            using var reception = await CreateAuthenticatedClientAsync("rec@test.com");
            var result = await StaffChat(reception, question);
            var body = result.GetRawText();
            Assert.Contains(due.AppointmentCode, body);
            Assert.DoesNotContain(cancelled.AppointmentCode, body);
            Assert.DoesNotContain(completed.AppointmentCode, body);
            if (clock.VietnamNow.TimeOfDay > new TimeSpan(0, 1, 0))
                Assert.Contains(result.GetProperty("cards").EnumerateArray().SelectMany(card => card.GetProperty("data").GetProperty("tables").EnumerateArray())
                    .SelectMany(table => table.GetProperty("rows").EnumerateArray())
                    .SelectMany(row => row.GetProperty("cells").EnumerateArray()),
                    cell => cell.GetString()?.Contains("Quá giờ hẹn", StringComparison.OrdinalIgnoreCase) == true);
        }
        finally
        {
            db.Appointments.RemoveRange(due, cancelled, completed);
            await db.SaveChangesAsync();
        }
    }

    [Theory]
    [InlineData("Người đầu tiên bị gì?", "Bệnh nhân Mai Quỳnh Tâm có dị ứng thuốc gì không?")]
    [InlineData("Ca đầu tiên đến khám vì sao?", "Xem dị ứng thuốc của bệnh nhân Mai Quỳnh Tâm")]
    [InlineData("Bệnh nhân thứ nhất khai triệu chứng gì?", "Bệnh nhân Mai Quỳnh Tâm từng dị ứng gì?")]
    [InlineData("nguoi thu 1 ly do den kham gi", "benh nhan Mai Quynh Tam bi di ung thuoc nao")]
    [InlineData("Người bệnh thứ nhất đến vì lý do gì?", "Xem dị ứng thuốc của bệnh nhân Mai Quỳnh Tâm")]
    [InlineData("Ca thứ 1 khám vì gì?", "Kiểm tra dị ứng của bệnh nhân Mai Quỳnh Tâm")]
    [InlineData("ca dau tien bi gi", "Bệnh nhân Mai Quỳnh Tâm từng dị ứng gì?")]
    public async Task Doctor_follow_up_and_allergies_are_limited_to_assigned_patients(string followUp, string allergyQuestion)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var clock = scope.ServiceProvider.GetRequiredService<IDateTimeProvider>();
        var day = clock.VietnamToday.AddDays(94);
        var facility = await Facility(db);
        var patient = new Patient { FullName = "Mai Quỳnh Tâm", MedicalRecordNumber = Unique("MRN") };
        db.Patients.Add(patient);
        await db.SaveChangesAsync();
        var appointment = await AddAppointment(db, facility, patient.Id, day, new TimeOnly(6, 13), AppointmentStatus.Confirmed, "Lý do được ghi tại buổi đặt hẹn");
        var allergy = new PatientAllergy { PatientId = patient.Id, AllergenName = "Hoạt chất kiểm thử", ReactionDescription = "Phản ứng do bệnh nhân báo" };
        try
        {
            using var doctor = await CreateAuthenticatedClientAsync("doc@test.com");
            var session = "sess_" + Guid.NewGuid().ToString("N");
            var list = await StaffChat(doctor, $"Danh sách ca khám ngày {day:dd/MM/yyyy} của tôi", session);
            Assert.Contains(appointment.AppointmentCode, list.GetRawText());
            var selected = await StaffChat(doctor, followUp, session);
            Assert.Contains(appointment.AppointmentCode, Message(selected));
            Assert.Contains("Lý do được ghi tại buổi đặt hẹn", Message(selected));
            var empty = await StaffChat(doctor, allergyQuestion);
            Assert.Contains("Chưa ghi nhận", Message(empty), StringComparison.OrdinalIgnoreCase);
            db.PatientAllergies.Add(allergy);
            await db.SaveChangesAsync();
            Assert.Contains("Hoạt chất kiểm thử", Message(await StaffChat(doctor, allergyQuestion)));
            using var receptionist = await CreateAuthenticatedClientAsync("rec@test.com");
            Assert.DoesNotContain("Hoạt chất kiểm thử", Message(await StaffChat(receptionist, allergyQuestion)));
        }
        finally
        {
            if (allergy.Id > 0) db.PatientAllergies.Remove(allergy);
            db.Appointments.Remove(appointment);
            db.Patients.Remove(patient);
            await db.SaveChangesAsync();
        }
    }

    private static string Message(JsonElement reply) => reply.GetProperty("message").GetString()!;
    private static Task<long> Facility(AppDbContext db) => db.StaffFacilityAssignments
        .Where(a => a.UserId == DoctorId && a.IsActive).Select(a => a.FacilityId).FirstAsync();

    private static async Task<Appointment> AddAppointment(AppDbContext db, long facility, long patient, DateOnly day, TimeOnly time,
        AppointmentStatus status, string reason = "Lý do ghi trên lịch")
    {
        var slot = await db.AppointmentSlots.SingleOrDefaultAsync(s => s.DoctorId == DoctorEntityId && s.SlotDate == day && s.StartTime == time);
        if (slot is null)
        {
            slot = new AppointmentSlot { DoctorId = DoctorEntityId, SlotDate = day, StartTime = time, EndTime = time.AddMinutes(15) };
            db.AppointmentSlots.Add(slot);
            await db.SaveChangesAsync();
        }
        var appointment = new Appointment
        {
            AppointmentCode = Unique("APT"), PatientId = patient, FacilityId = facility, DoctorId = DoctorEntityId, SpecialtyId = SpecialtyEntityId,
            AppointmentSlotId = slot.Id, AppointmentDate = day, StartTime = time, EndTime = slot.EndTime, Status = status, Reason = reason
        };
        db.Appointments.Add(appointment);
        await db.SaveChangesAsync();
        return appointment;
    }

    private static async Task<AiChatResponseDto> PatientChat(HttpClient client, string question, string? sessionId = null,
        List<ChatMessageDto>? context = null)
    {
        var response = await client.PostAsJsonAsync("/api/v1/ai/chat", new AiChatRequestDto
        {
            Message = question, SessionId = sessionId, Context = context ?? []
        });
        var raw = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, raw);
        using var json = JsonDocument.Parse(raw);
        return json.RootElement.TryGetProperty("data", out var data)
            ? data.Deserialize<AiChatResponseDto>(new JsonSerializerOptions(JsonSerializerDefaults.Web))!
            : json.RootElement.Deserialize<AiChatResponseDto>(new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
    }

    private static async Task<JsonElement> StaffChat(HttpClient client, string question, string? sessionId = null)
    {
        var response = await client.PostAsJsonAsync("/api/v1/ai/copilot/chat", new { message = question, sessionId });
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.GetProperty("data").Clone();
    }

    private static string?[] Tools(JsonElement response) =>
        response.GetProperty("executedToolNames").EnumerateArray().Select(tool => tool.GetString()).ToArray();

    private static string Unique(string prefix) => $"{prefix}-{Guid.NewGuid():N}"[..24];
}
