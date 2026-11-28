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
public sealed class StaffCopilotLookupTests(CustomWebApplicationFactory factory) : IntegrationTestBase(factory)
{
    [Fact]
    public async Task Doctor_date_and_week_counts_match_scoped_cases_and_first_page_is_twenty()
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var today = Today(scope);
        var week = StaffCopilotPeriod.Parse("tuần này", today)!;
        var facility = await FacilityAsync(db);
        var patient = await PatientAsync(db, facility, "Bệnh nhân Kiểm thử lịch bác sĩ");
        for (var i = 0; i < 22; i++)
            await AppointmentAsync(db, facility, patient.Id, today.AddDays(1), new TimeOnly(7, i), AppointmentStatus.Completed);
        var noShow = await AppointmentAsync(db, facility, patient.Id, today.AddDays(1), new TimeOnly(7, 22), AppointmentStatus.NoShow);
        await AppointmentAsync(db, facility, patient.Id, today.AddDays(1), new TimeOnly(6, 0), AppointmentStatus.Completed, Doctor2EntityId);
        var explicitAppointment = await AppointmentAsync(db, facility, patient.Id, today.AddDays(2), new TimeOnly(7, 24), AppointmentStatus.Completed);
        var client = await CreateAuthenticatedClientAsync("doc@test.com");
        const string query = "Ngày mai tôi có lịch khám những ai";
        var tomorrow = await ChatAsync(client, new { message = query });
        var card = Lookup(tomorrow);
        Assert.StartsWith($"Ngày {today.AddDays(1):dd/MM/yyyy}", Message(tomorrow));
        var expectedTomorrow = await db.Appointments.CountAsync(a => a.DoctorId == DoctorEntityId && a.FacilityId == facility &&
            a.AppointmentDate == today.AddDays(1) && a.PatientVisit == null);
        expectedTomorrow += await db.PatientVisits.CountAsync(v => v.AssignedDoctorId == DoctorEntityId && v.FacilityId == facility &&
            v.VisitDate == today.AddDays(1));
        Assert.Contains($"Tổng {expectedTomorrow} ca", Message(tomorrow));
        Assert.Contains("Vắng mặt 1", Message(tomorrow));
        Assert.Equal(20, Rows(card).Count);
        Assert.Equal(2, card.GetProperty("nextPage").GetInt32());
        Assert.Contains("/examination", Rows(card)[0].GetRawText());
        var next = await ChatAsync(client, new { message = query, lookupPage = 2 });
        Assert.Equal(expectedTomorrow - 20, Rows(Lookup(next)).Count);
        Assert.Contains(noShow.AppointmentCode, Cells(Lookup(next)));
        var explicitDate = await ChatAsync(client, new { message = $"Danh sách bệnh nhân tôi khám ngày {today.AddDays(2):dd/MM/yyyy}" });
        Assert.Contains(explicitAppointment.AppointmentCode, Cells(Lookup(explicitDate)));
        var count = await ChatAsync(client, new { message = "Tuần này tôi khám bao nhiêu ca, bao nhiêu ca vắng mặt?" });
        Assert.StartsWith(week.Label, Message(count));
        var expected = await db.Appointments.CountAsync(a => a.DoctorId == DoctorEntityId && a.FacilityId == facility &&
            a.AppointmentDate >= week.From && a.AppointmentDate <= week.To && a.PatientVisit == null);
        expected += await db.PatientVisits.CountAsync(v => v.AssignedDoctorId == DoctorEntityId && v.FacilityId == facility &&
            v.VisitDate >= week.From && v.VisitDate <= week.To);
        Assert.Contains($"Tổng {expected} ca", Message(count));
        Assert.Empty(Lookup(count).GetProperty("tables").EnumerateArray());
    }

    [Fact]
    public async Task History_and_overdue_open_case_are_scoped_to_the_assigned_doctor()
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var today = Today(scope);
        var facility = await FacilityAsync(db);
        var patient = await PatientAsync(db, facility, "Trần Đăng Khoa", "0983700010");
        var other = await PatientAsync(db, facility, "Người bệnh Riêng Của Bác Sĩ Khác");
        var history = await VisitAsync(db, facility, patient.Id, today.AddDays(-7), VisitStatus.Completed);
        var open = await VisitAsync(db, facility, patient.Id, today.AddDays(-2), VisitStatus.InConsultation);
        var foreign = await VisitAsync(db, facility, other.Id, today.AddDays(-1), VisitStatus.Completed, Doctor2EntityId);
        db.VisitSummaries.AddRange(
            new VisitSummary { PatientVisitId = history.Id, DoctorId = DoctorEntityId, Diagnosis = "Chẩn đoán mẫu được phép", Summary = "Tiền sử kiểm thử", CompletedAtUtc = DateTime.UtcNow },
            new VisitSummary { PatientVisitId = foreign.Id, DoctorId = Doctor2EntityId, Diagnosis = "Hồ sơ riêng bác sĩ khác" });
        db.Prescriptions.Add(new Prescription
        {
            PatientVisitId = history.Id, PatientId = patient.Id, DoctorId = DoctorEntityId, Status = PrescriptionStatus.Issued,
            Items = [new PrescriptionItem { MedicineId = MedicineEntityId, Quantity = 1 }]
        });
        db.PatientAllergies.Add(new PatientAllergy { PatientId = patient.Id, AllergenName = "Dị nguyên kiểm thử" });
        var service = new DiagnosticService { Name = "Xét nghiệm kiểm thử", Code = Code("DV") };
        var order = new DiagnosticOrder
        {
            PatientVisitId = open.Id, PatientId = patient.Id, OrderingDoctorId = DoctorEntityId,
            OrderCode = Code("CLS"), FacilityId = facility, Status = DiagnosticOrderStatus.Completed,
            Items = [new DiagnosticOrderItem { DiagnosticService = service, Result = new DiagnosticResult { ResultText = "Kết quả kiểm thử" } }]
        };
        db.DiagnosticOrders.Add(order);
        await db.SaveChangesAsync();

        var doctor = await CreateAuthenticatedClientAsync("doc@test.com");
        var byName = await ChatAsync(doctor, new { message = "Tóm tắt hồ sơ bệnh nhân Trần Đăng Khoa" });
        Assert.Contains("Chẩn đoán mẫu được phép", Cells(Lookup(byName)));
        Assert.Contains(Cells(Lookup(byName)), c => c?.Contains("Đã phát hành", StringComparison.Ordinal) == true);
        var byNumber = await ChatAsync(doctor, new { message = $"Tìm bệnh nhân {patient.ShortCode}" });
        Assert.Contains("Chẩn đoán mẫu được phép", Cells(Lookup(byNumber)));
        var blocked = await ChatAsync(doctor, new { message = $"Tìm bệnh nhân {other.FullName}" });
        Assert.Contains("Không tìm thấy bệnh nhân", Message(blocked));

        var summary = await ChatAsync(doctor, new
        {
            message = "Tóm tắt bệnh nhân đang mở",
            currentRoute = $"/doctor/visits/{open.Id}/examination",
            resourceContext = new { visitId = open.Id }
        });
        Assert.StartsWith($"Ngày {open.VisitDate:dd/MM/yyyy}", Message(summary));
        var details = Lookup(summary);
        Assert.Contains("Dị nguyên kiểm thử", Cells(details));
        Assert.Contains("Tiền sử kiểm thử", Cells(details));
        Assert.Contains("Kết quả kiểm thử", Cells(details));
        Assert.Contains($"?tab=diagnostics", details.GetRawText());
        var denied = await ChatAsync(doctor, new { message = "Tóm tắt bệnh nhân đang mở", resourceContext = new { visitId = foreign.Id } });
        Assert.Equal("RESOURCE_SCOPE_DENIED", denied.GetProperty("errorCode").GetString());
    }

    [Fact]
    public async Task Reception_filters_ranks_and_searches_names_codes_and_phone_without_clinical_data()
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var tomorrow = Today(scope).AddDays(1);
        var facility = await FacilityAsync(db);
        var specialty = new Specialty { SpecialtyCode = Code("SP"), Name = "Khoa Nhi kiểm thử", IsActive = true };
        db.Specialties.Add(specialty);
        var first = await PatientAsync(db, facility, "Vũ Thị Mai Kiểm Thử", "0983000005");
        var second = await PatientAsync(db, facility, first.FullName, "0983000099");
        var own = await AppointmentAsync(db, facility, first.Id, tomorrow, new TimeOnly(8, 10), AppointmentStatus.Pending, specialty: specialty.Id);
        await AppointmentAsync(db, facility, second.Id, tomorrow, new TimeOnly(8, 11), AppointmentStatus.Completed, specialty: specialty.Id);
        await AppointmentAsync(db, facility, first.Id, tomorrow.AddDays(1), new TimeOnly(8, 12), AppointmentStatus.Completed, specialty: specialty.Id);
        db.VisitSummaries.Add(new VisitSummary { AppointmentId = own.Id, DoctorId = DoctorEntityId, Diagnosis = "Dữ liệu cấm với lễ tân" });
        await db.SaveChangesAsync();
        var client = await CreateAuthenticatedClientAsync("rec@test.com");
        var list = await ChatAsync(client, new { message = "Lịch hẹn ngày mai khoa Nhi kiểm thử chờ xác nhận" });
        Assert.StartsWith($"Ngày {tomorrow:dd/MM/yyyy}", Message(list));
        Assert.Single(Rows(Lookup(list)));
        Assert.Contains(own.AppointmentCode, Cells(Lookup(list)));
        Assert.Contains("Xác nhận", Rows(Lookup(list))[0].GetProperty("actions")[0].GetProperty("label").GetString());
        var ranking = await ChatAsync(client, new { message = "ngày mai có bao nhiêu lịch hẹn, khoa nào đông nhất" });
        Assert.Contains("Nhiều lịch hẹn nhất", Message(ranking));
        Assert.Contains(specialty.Name, Cells(Lookup(ranking)));
        var phone = await ChatAsync(client, new { message = "Bệnh nhân số điện thoại 0983000005 có những lịch hẹn nào?" });
        Assert.Contains(first.FullName, Cells(Lookup(phone)));
        Assert.DoesNotContain("Dữ liệu cấm với lễ tân", phone.ToString());
        var matches = await ChatAsync(client, new { message = "Tìm lịch hẹn của bệnh nhân Vu Thi Mai Kiem Thu" });
        Assert.Equal(2, Lookup(matches).GetProperty("choices").GetArrayLength());
        var byCode = await ChatAsync(client, new { message = $"Tìm lịch hẹn của bệnh nhân {first.ShortCode}" });
        Assert.Contains(own.AppointmentCode, Cells(Lookup(byCode)));
    }

    [Fact]
    public async Task Reception_available_slots_use_existing_rules_and_shift_filter()
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var tomorrow = Today(scope).AddDays(1);
        while (!db.OperatingHours.IsOpen(tomorrow)) tomorrow = tomorrow.AddDays(1);
        var specialty = new Specialty { SpecialtyCode = Code("SP"), Name = "Da liễu kiểm thử", IsActive = true };
        db.DoctorSpecialties.Add(new DoctorSpecialty { DoctorId = DoctorEntityId, Specialty = specialty });
        db.DoctorWorkSchedules.Add(new DoctorWorkSchedule { DoctorId = DoctorEntityId, WorkDate = tomorrow, StartTime = new TimeOnly(7, 0), EndTime = new TimeOnly(17, 0), IsActive = true });
        await SlotAsync(db, DoctorEntityId, tomorrow, new TimeOnly(9, 35));
        await SlotAsync(db, DoctorEntityId, tomorrow, new TimeOnly(14, 35));
        await db.SaveChangesAsync();
        var reply = await ChatAsync(await CreateAuthenticatedClientAsync("rec@test.com"), new { message = $"Khoa Da liễu kiểm thử buổi sáng ngày {tomorrow:dd/MM/yyyy} còn giờ nào?" });
        Assert.Contains("09:35–10:05", Cells(Lookup(reply)));
        Assert.DoesNotContain("14:35–15:05", Cells(Lookup(reply)));
        Assert.Contains("/reception", Lookup(reply).GetProperty("actions")[0].GetProperty("route").GetString());
    }

    [Fact]
    public async Task Admin_overview_revenue_no_shows_and_open_visits_use_database_periods()
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var clock = scope.ServiceProvider.GetRequiredService<IDateTimeProvider>();
        var today = clock.VietnamToday;
        var facility = await FacilityAsync(db);
        var patient = await PatientAsync(db, facility, "Bệnh nhân Mẫu Thống Kê");
        var recent = today.AddDays(-1);
        var appointment = await AppointmentAsync(db, facility, patient.Id, recent, new TimeOnly(8, 53), AppointmentStatus.NoShow);
        await AppointmentAsync(db, facility, patient.Id, recent, new TimeOnly(9, 53), AppointmentStatus.Completed);
        await AppointmentAsync(db, facility, patient.Id, recent, new TimeOnly(10, 53), AppointmentStatus.Cancelled);
        var month = new DateOnly(recent.Year, recent.Month, 1);
        var payment = new Payment
        {
            PaymentCode = Code("PAY"), Amount = 54321m, ReceivedByUserId = ReceptionistId,
            ReceivedAtUtc = clock.ConvertVietnamToUtc(recent.ToDateTime(new TimeOnly(9, 0))), Status = PaymentStatus.Succeeded,
            Invoice = new Invoice { InvoiceCode = Code("HD"), AppointmentId = appointment.Id, PatientId = patient.Id, Status = InvoiceStatus.Paid,
                TotalAmount = 54321m, Subtotal = 54321m, CreatedByUserId = ReceptionistId, RowVersion = Guid.NewGuid().ToByteArray() }
        };
        db.Payments.Add(payment);
        await VisitAsync(db, facility, patient.Id, recent, VisitStatus.InConsultation);
        await db.SaveChangesAsync();

        var admin = await CreateAuthenticatedClientAsync("admin@test.com");
        var overview = await ChatAsync(admin, new { message = "Tổng quan tuần này" });
        Assert.StartsWith(StaffCopilotPeriod.Parse("tuần này", today)!.Label, Message(overview));
        Assert.Contains("Kỳ trước", Lookup(overview).GetProperty("tables")[0].GetProperty("columns").EnumerateArray().Select(x => x.GetString()));
        var daily = await ChatAsync(admin, new { message = $"Tổng quan từ {recent:dd/MM/yyyy} đến {recent:dd/MM/yyyy}" });
        Assert.Contains("1 lịch hủy", Message(daily));
        Assert.Contains("1 lịch vắng mặt", Message(daily));
        var revenue = await ChatAsync(admin, new { message = $"Doanh thu tháng {month.Month}/{month.Year} theo khoa" });
        Assert.Contains("54.321 ₫", Cells(Lookup(revenue)));
        Assert.StartsWith(StaffCopilotPeriod.Parse($"tháng {month.Month}/{month.Year}", today)!.Label, Message(revenue));
        var absence = await ChatAsync(admin, new { message = "Phân tích tỉ lệ vắng mặt theo chuyên khoa trong 30 ngày qua và đề xuất cách giảm vắng mặt" });
        Assert.Equal(2, Lookup(absence).GetProperty("tables").GetArrayLength());
        Assert.InRange(Lookup(absence).GetProperty("suggestions").GetArrayLength(), 2, 3);
        var absenceOneDay = await ChatAsync(admin, new { message = $"Khoa nào hay bị vắng mặt ngày {recent:dd/MM/yyyy}?" });
        Assert.Contains("1/2", Message(absenceOneDay));
        Assert.Contains("50%", Cells(Lookup(absenceOneDay)));
        var metrics = await ChatAsync(admin, new { message = "Chỉ số hôm nay" });
        var data = Card(metrics, "admin_dashboard_metrics");
        var overdue = await db.PatientVisits.CountAsync(v => v.VisitDate < today && v.Status == VisitStatus.InConsultation);
        Assert.Equal(overdue, data.GetProperty("overdueVisits").GetInt32());
        Assert.True(data.GetProperty("activeVisits").GetInt32() >= overdue);
        Assert.DoesNotContain(patient.FullName, metrics.ToString());
    }

    [Theory]
    [InlineData("rec@test.com", "Chẩn đoán của bệnh nhân Trần Đăng Khoa")]
    [InlineData("admin@test.com", "Chẩn đoán của bệnh nhân Trần Đăng Khoa")]
    [InlineData("doc@test.com", "Mở bảng lương tuần này")]
    [InlineData("admin@test.com", "Tính mức tồn kho riêng trong tuần này")]
    [InlineData("rec@test.com", "Xuất bảng lương hôm qua")]
    public async Task Unsupported_or_clinical_queries_return_no_cards_or_provider_data(string email, string message)
    {
        var reply = await ChatAsync(await CreateAuthenticatedClientAsync(email), new { message });
        Assert.Empty(reply.GetProperty("cards").EnumerateArray());
        Assert.Contains("Bạn có thể hỏi", Message(reply));
    }

    private static async Task<JsonElement> ChatAsync(HttpClient client, object body)
    {
        var response = await client.PostAsJsonAsync("/api/v1/ai/copilot/chat", body);
        var raw = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, raw);
        using var parsed = JsonDocument.Parse(raw);
        var reply = parsed.RootElement.GetProperty("data").Clone();
        Assert.Equal("NotCalled", reply.GetProperty("providerState").GetString());
        return reply;
    }

    private static string Message(JsonElement reply) => reply.GetProperty("message").GetString()!;
    private static JsonElement Lookup(JsonElement reply) => Card(reply, "staff_lookup");
    private static JsonElement Card(JsonElement reply, string type)
    {
        var card = reply.GetProperty("cards").EnumerateArray().SingleOrDefault(c => c.GetProperty("type").GetString() == type);
        Assert.True(card.ValueKind == JsonValueKind.Object, Message(reply));
        return card.GetProperty("data");
    }
    private static List<JsonElement> Rows(JsonElement card) =>
        card.GetProperty("tables").EnumerateArray().SelectMany(t => t.GetProperty("rows").EnumerateArray()).ToList();
    private static IEnumerable<string?> Cells(JsonElement card) =>
        Rows(card).SelectMany(r => r.GetProperty("cells").EnumerateArray()).Select(c => c.GetString());
    private static DateOnly Today(IServiceScope scope) => scope.ServiceProvider.GetRequiredService<IDateTimeProvider>().VietnamToday;
    private static string Code(string prefix) => $"{prefix}-{Guid.NewGuid():N}"[..24];

    private static Task<long> FacilityAsync(AppDbContext db) => db.StaffFacilityAssignments
        .Where(a => a.UserId == DoctorId && a.IsActive).Select(a => a.FacilityId).FirstAsync();

    private static async Task<Patient> PatientAsync(AppDbContext db, long facility, string name, string? phone = null)
    {
        var patient = new Patient
        {
            FullName = name, MedicalRecordNumber = Code("MRN"), ShortCode = $"BN{Random.Shared.Next(100000000, 999999999)}",
            PhoneNumber = phone, DateOfBirth = new DateOnly(1981, 3, 15), PrimaryFacilityId = facility
        };
        db.Patients.Add(patient);
        await db.SaveChangesAsync();
        return patient;
    }

    private static async Task<AppointmentSlot> SlotAsync(AppDbContext db, long doctor, DateOnly day, TimeOnly time)
    {
        var existing = await db.AppointmentSlots.SingleOrDefaultAsync(s => s.DoctorId == doctor && s.SlotDate == day && s.StartTime == time);
        if (existing is not null) return existing;
        var slot = new AppointmentSlot { DoctorId = doctor, SlotDate = day, StartTime = time, EndTime = time.AddMinutes(30) };
        db.AppointmentSlots.Add(slot);
        await db.SaveChangesAsync();
        return slot;
    }

    private static async Task<Appointment> AppointmentAsync(AppDbContext db, long facility, long patient, DateOnly day, TimeOnly time,
        AppointmentStatus status, long? doctor = null, long? specialty = null)
    {
        var slot = await SlotAsync(db, doctor ?? DoctorEntityId, day, time);
        var appointment = new Appointment
        {
            AppointmentCode = Code("APT"), PatientId = patient, FacilityId = facility, DoctorId = slot.DoctorId,
            SpecialtyId = specialty ?? SpecialtyEntityId, AppointmentSlotId = slot.Id, AppointmentDate = day,
            StartTime = slot.StartTime, EndTime = slot.EndTime, Status = status, Reason = "Lý do khám kiểm thử"
        };
        db.Appointments.Add(appointment);
        await db.SaveChangesAsync();
        return appointment;
    }

    private static async Task<PatientVisit> VisitAsync(AppDbContext db, long facility, long patient, DateOnly day, VisitStatus status, long? doctor = null)
    {
        var department = await db.Departments.FirstAsync(d => d.FacilityId == facility);
        var queue = await db.PatientVisits.MaxAsync(v => (int?)v.QueueNumber) ?? 0;
        var visit = new PatientVisit
        {
            VisitCode = Code("VIS"), PatientId = patient, FacilityId = facility, DepartmentId = department.Id,
            AssignedDoctorId = doctor ?? DoctorEntityId, VisitDate = day, QueueNumber = queue + 1, Status = status,
            CreatedByUserId = ReceptionistId, ChiefComplaint = "Lý do khám kiểm thử"
        };
        db.PatientVisits.Add(visit);
        await db.SaveChangesAsync();
        return visit;
    }
}
