using ClinicManagement.Application.Common.Interfaces;
using ClinicManagement.Domain.Entities;
using ClinicManagement.Domain.Enums;
using ClinicManagement.Infrastructure.AI.Planning;
using ClinicManagement.Infrastructure.AI.Tools;
using ClinicManagement.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using static ClinicManagement.IntegrationTests.CopilotWaveBTestData;

namespace ClinicManagement.IntegrationTests;

public sealed class DoctorPeriodStatsTests(CustomWebApplicationFactory factory) : IntegrationTestBase(factory)
{
    [Fact]
    public async Task Doctor_period_stats_show_every_status_compare_with_previous_period_and_hide_other_doctors()
    {
        await SeedAsync();
        var doctor = await CreateAuthenticatedClientAsync("doc@test.com");
        var reply = await ChatAsync(doctor, "Thống kê tháng 3/2019 so với tháng 2/2019");

        Assert.StartsWith("Từ 01/03/2019 đến 31/03/2019", Message(reply));
        Assert.Contains("Tổng 5 ca · Đã khám xong 3 · Vắng mặt 1 · Đã hủy 0 · Đang khám 1.", Message(reply));
        Assert.Contains("Thời gian khám trung bình 15 phút.", Message(reply));
        var card = Lookup(reply);
        var metrics = card.GetProperty("metrics").EnumerateArray().ToDictionary(
            m => m.GetProperty("label").GetString()!, m => (Value: m.GetProperty("value").GetString(), Hint: m.GetProperty("hint").GetString()));
        Assert.Equal(["Đã khám xong", "Vắng mặt", "Đã hủy", "Đang khám"], metrics.Keys);
        Assert.Equal(("0", "Kỳ trước 1 · −1"), metrics["Đã hủy"]);

        var compared = Table(card, "So với kỳ trước (01/02/2019 – 28/02/2019)")!.Value;
        Assert.Equal(["Tổng ca", "5", "2", "+3", "+150%"], Row(compared, "Tổng ca"));
        Assert.Equal(["Đã hủy", "0", "1", "−1", "−100%"], Row(compared, "Đã hủy"));
        Assert.Equal(["Vắng mặt", "1", "0", "+1", "Kỳ trước bằng 0"], Row(compared, "Vắng mặt"));
        Assert.Equal(["Thời gian khám trung bình", "15 phút", "Chưa có dữ liệu", "—", "—"], Row(compared, "Thời gian khám trung bình"));
        Assert.Equal("1", Row(compared, "Bệnh nhân tái khám")[1]);

        Assert.Equal(["J06 · Viêm họng cấp", "2"], Rows(Table(card, "Top 5 chẩn đoán")!.Value)[0]);
        var medicines = Rows(Table(card, "Top 5 thuốc đã kê")!.Value);
        Assert.Equal(["Thuốc thống kê X", "2", "14"], medicines[0]);
        Assert.Equal(["Thuốc thống kê Y", "1", "5"], medicines[1]);
        Assert.DoesNotContain(medicines, m => m[0] == "Thuốc nháp Z");

        var raw = reply.GetRawText();
        Assert.DoesNotContain("Z99", raw);
        Assert.DoesNotContain("Thuốc riêng bác sĩ khác", raw);
        Assert.DoesNotContain("Người bệnh của bác sĩ khác", raw);
    }

    [Theory]
    [InlineData("Tháng 3/2019 tôi khám bao nhiêu ca?")]
    [InlineData("tháng 3/2019 so sánh với tháng 2/2019 giúp tôi")]
    public async Task Month_count_and_comparison_questions_use_the_period_stats(string question)
    {
        await SeedAsync();
        var reply = await ChatAsync(await CreateAuthenticatedClientAsync("doc@test.com"), question);
        Assert.Contains("Đã hủy 0", Message(reply));
        Assert.NotNull(Table(Lookup(reply), "So với kỳ trước"));
    }

    [Fact]
    public async Task Period_stats_with_no_cases_still_list_every_status_as_zero()
    {
        var reply = await ChatAsync(await CreateAuthenticatedClientAsync("doc2@test.com"), "Thống kê tháng 1/2011");
        Assert.Contains("Tổng 0 ca · Đã khám xong 0 · Vắng mặt 0 · Đã hủy 0 · Đang khám 0.", Message(reply));
        Assert.Contains("Chưa đủ dữ liệu thời gian khám.", Message(reply));
        Assert.Equal(4, Lookup(reply).GetProperty("metrics").GetArrayLength());
        Assert.Empty(Rows(Table(Lookup(reply), "Top 5 chẩn đoán")!.Value));
    }

    [Fact]
    public async Task Other_roles_cannot_call_the_doctor_stats_tool()
    {
        var reply = await ChatAsync(await CreateAuthenticatedClientAsync("rec@test.com"), "Thống kê tháng 3/2019 so với tháng 2/2019");
        Assert.DoesNotContain(reply.GetProperty("executedToolNames").EnumerateArray(), t => t.GetString() == "doctor.period_stats");
    }

    [Theory]
    [InlineData("2026-12-01", "2026-12-03", "2026-11-01", "2026-11-03")]
    [InlineData("2026-10-01", "2026-12-03", "2026-07-01", "2026-09-03")]
    [InlineData("2026-03-01", "2026-03-31", "2026-02-01", "2026-02-28")]
    [InlineData("2026-11-30", "2026-12-06", "2026-11-23", "2026-11-29")]
    [InlineData("2026-06-01", "2026-06-07", "2026-05-25", "2026-05-31")]
    [InlineData("2026-12-03", "2026-12-03", "2026-12-02", "2026-12-02")]
    public void Previous_period_follows_calendar_months_quarters_and_weeks(string from, string to, string prevFrom, string prevTo)
    {
        var previous = RoleCopilotToolHandler.PreviousPeriod(new StaffCopilotPeriod(DateOnly.Parse(from), DateOnly.Parse(to)));
        Assert.Equal((DateOnly.Parse(prevFrom), DateOnly.Parse(prevTo)), (previous.From, previous.To));
    }

    private async Task SeedAsync()
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        if (db.Patients.Any(p => p.FullName == "Người bệnh thống kê A")) return;
        var clock = scope.ServiceProvider.GetRequiredService<IDateTimeProvider>();
        var facility = await FacilityAsync(db);
        var a = await PatientAsync(db, facility, "Người bệnh thống kê A");
        var b = await PatientAsync(db, facility, "Người bệnh thống kê B");
        var c = await PatientAsync(db, facility, "Người bệnh thống kê C");
        var d = await PatientAsync(db, facility, "Người bệnh thống kê D");
        var e = await PatientAsync(db, facility, "Người bệnh thống kê E");
        var foreign = await PatientAsync(db, facility, "Người bệnh của bác sĩ khác");
        var x = await MedicineAsync(db, "Thuốc thống kê X");
        var y = await MedicineAsync(db, "Thuốc thống kê Y");
        var z = await MedicineAsync(db, "Thuốc nháp Z");
        var secret = await MedicineAsync(db, "Thuốc riêng bác sĩ khác");
        DateTime At(int day, int minute) => clock.ConvertVietnamToUtc(new DateTime(2019, 3, day, 9, minute, 0));

        var v1 = await VisitAsync(db, facility, a.Id, new DateOnly(2019, 3, 5), VisitStatus.Completed, DoctorEntityId);
        var v2 = await VisitAsync(db, facility, b.Id, new DateOnly(2019, 3, 6), VisitStatus.Completed, DoctorEntityId);
        await VisitAsync(db, facility, c.Id, new DateOnly(2019, 3, 7), VisitStatus.InConsultation, DoctorEntityId);
        await AppointmentAsync(db, facility, d.Id, new DateOnly(2019, 3, 8), new TimeOnly(8, 0), AppointmentStatus.NoShow, DoctorEntityId, SpecialtyEntityId);
        var a2 = await AppointmentAsync(db, facility, b.Id, new DateOnly(2019, 3, 9), new TimeOnly(8, 0), AppointmentStatus.Completed, DoctorEntityId, SpecialtyEntityId);
        await VisitAsync(db, facility, a.Id, new DateOnly(2019, 2, 10), VisitStatus.Completed, DoctorEntityId);
        await AppointmentAsync(db, facility, e.Id, new DateOnly(2019, 2, 11), new TimeOnly(8, 0), AppointmentStatus.Cancelled, DoctorEntityId, SpecialtyEntityId);
        v1.ConsultationStartedAtUtc = At(5, 0);
        v2.ConsultationStartedAtUtc = At(6, 0);
        db.VisitSummaries.AddRange(
            new VisitSummary { PatientVisitId = v1.Id, DoctorId = DoctorEntityId, DiagnosisCode = "J06", Diagnosis = "Viêm họng cấp", CompletedAtUtc = At(5, 20) },
            new VisitSummary { PatientVisitId = v2.Id, DoctorId = DoctorEntityId, DiagnosisCode = "j06", Diagnosis = "Viêm họng cấp", CompletedAtUtc = At(6, 10) },
            new VisitSummary { AppointmentId = a2.Id, DoctorId = DoctorEntityId, DiagnosisCode = "K29", Diagnosis = "Viêm dạ dày" });
        db.Prescriptions.AddRange(
            Prescription(v1.Id, null, a.Id, DoctorEntityId, PrescriptionStatus.Issued, (x.Id, 10), (y.Id, 5)),
            Prescription(v2.Id, null, b.Id, DoctorEntityId, PrescriptionStatus.Dispensed, (x.Id, 4)),
            Prescription(null, a2.Id, b.Id, DoctorEntityId, PrescriptionStatus.Draft, (z.Id, 3)));

        var other = await VisitAsync(db, facility, foreign.Id, new DateOnly(2019, 3, 5), VisitStatus.Completed, Doctor2EntityId);
        await AppointmentAsync(db, facility, foreign.Id, new DateOnly(2019, 3, 10), new TimeOnly(8, 0), AppointmentStatus.NoShow, Doctor2EntityId, SpecialtyEntityId);
        db.VisitSummaries.Add(new VisitSummary { PatientVisitId = other.Id, DoctorId = Doctor2EntityId, DiagnosisCode = "Z99", Diagnosis = "Bệnh riêng" });
        db.Prescriptions.Add(Prescription(other.Id, null, foreign.Id, Doctor2EntityId, PrescriptionStatus.Issued, (secret.Id, 7)));
        await db.SaveChangesAsync();
    }

    private static Prescription Prescription(long? visit, long? appointment, long patient, long doctor, PrescriptionStatus status,
        params (long Medicine, int Quantity)[] items) => new()
    {
        PatientVisitId = visit, AppointmentId = appointment, PatientId = patient, DoctorId = doctor, Status = status,
        Items = items.Select(i => new PrescriptionItem { MedicineId = i.Medicine, Quantity = i.Quantity, Dosage = "1 viên", Frequency = "2 lần/ngày" }).ToList()
    };
}
