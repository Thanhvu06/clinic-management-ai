using ClinicManagement.Application.Common.Interfaces;
using ClinicManagement.Domain.Entities;
using ClinicManagement.Domain.Enums;
using ClinicManagement.Infrastructure.Expiry;
using ClinicManagement.Infrastructure.Identity;
using ClinicManagement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static ClinicManagement.IntegrationTests.CopilotWaveBTestData;

namespace ClinicManagement.IntegrationTests;

public sealed class OperationalSuggestionsTests(CustomWebApplicationFactory factory) : IntegrationTestBase(factory)
{
    [Fact]
    public async Task Each_rule_fires_only_on_its_evidence_and_says_when_data_is_missing()
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var clock = scope.ServiceProvider.GetRequiredService<IDateTimeProvider>();
        await db.Medicines.ExecuteUpdateAsync(m => m.SetProperty(x => x.StockQuantity, 1_000_000).SetProperty(x => x.ReorderLevel, 10));
        var admin = await CreateAuthenticatedClientAsync("admin@test.com");

        var empty = await ChatAsync(admin, "Có gì cần cải thiện từ 01/03/2012 đến 31/03/2012?");
        Assert.Contains("Chưa có gợi ý nào", Message(empty));
        var emptyCard = Lookup(empty);
        Assert.Null(Table(emptyCard, "Gợi ý vận hành"));
        var missing = Rows(Table(emptyCard, "Chưa đủ dữ liệu")!.Value);
        Assert.Contains(missing, r => r[0] == "Vắng mặt theo khoa, khung giờ" && r[1].Contains("kỳ này có 0"));
        Assert.Contains(missing, r => r[0] == "Khoa quá tải, khoa trống");

        await SeedMarch2013Async(db, clock);
        await db.Medicines.ExecuteUpdateAsync(m => m.SetProperty(x => x.IsActive, false));
        var noMedicines = Lookup(await ChatAsync(admin, "Có gì cần cải thiện từ 01/03/2012 đến 31/03/2012?"));
        Assert.Contains(Rows(Table(noMedicines, "Chưa đủ dữ liệu")!.Value), r => r[0] == "Thuốc sắp hết");
        await MedicineAsync(db, "Thuốc kiểm thử sắp hết", stock: 2, reorder: 10);
        await MedicineAsync(db, "Thuốc kiểm thử còn nhiều", stock: 500, reorder: 10);

        var reply = await ChatAsync(admin, "Có gì cần cải thiện từ 01/03/2013 đến 31/03/2013?");
        var insights = Rows(Table(Lookup(reply), "Gợi ý vận hành")!.Value);
        Assert.Null(Table(Lookup(reply), "Chưa đủ dữ liệu"));
        Assert.Contains($"{insights.Length} gợi ý cần xem", Message(reply));

        var noShow = Assert.Single(insights, r => r[0] == "Vắng mặt");
        Assert.Contains("Khoa vắng mặt kiểm thử, buổi sáng", noShow[1]);
        Assert.Equal("4/6 lịch vắng mặt (66,7%), mức chung 11,1%.", noShow[2]);
        Assert.Contains(insights, r => r[0] == "Khoa quá tải" && r[1].Contains("Khoa đông kiểm thử") && r[2] == "Đã lấp 9/10 khung giờ (90%).");
        Assert.Contains(insights, r => r[0] == "Khoa trống" && r[1].Contains("Khoa vắng khách kiểm thử") && r[2] == "Mới lấp 1/12 khung giờ (8,3%).");
        Assert.DoesNotContain(insights, r => r[1].Contains("Khoa vừa phải kiểm thử"));
        var expired = Assert.Single(insights, r => r[0] == "Lịch chờ xác nhận tự hủy");
        Assert.Equal("3 lịch bị tự hủy vì quá hạn xác nhận; nhiều nhất Khoa vắng mặt kiểm thử (3).", expired[2]);
        var overdue = Assert.Single(insights, r => r[0] == "Lượt khám mở quá giờ");
        Assert.Contains("Doctor 2", overdue[1]);
        Assert.Equal("2 lượt khám từ ngày trước vẫn chưa hoàn tất.", overdue[2]);
        var stock = Assert.Single(insights, r => r[0] == "Thuốc sắp hết");
        Assert.Contains("Thuốc kiểm thử sắp hết còn 2/10 viên", stock[2]);
        Assert.DoesNotContain("Thuốc kiểm thử còn nhiều", stock[2]);
    }

    private async Task SeedMarch2013Async(AppDbContext db, IDateTimeProvider clock)
    {
        var facility = await FacilityAsync(db);
        var patient = await PatientAsync(db, facility, "Người bệnh gợi ý vận hành");
        var absentSpecialty = Specialty(db, "Khoa vắng mặt kiểm thử");
        var busySpecialty = Specialty(db, "Khoa đông kiểm thử");
        var idleSpecialty = Specialty(db, "Khoa vắng khách kiểm thử");
        var moderateSpecialty = Specialty(db, "Khoa vừa phải kiểm thử");
        await db.SaveChangesAsync();
        var busy = await DoctorAsync(db, "Bác sĩ đông khách", busySpecialty.Id);
        var idle = await DoctorAsync(db, "Bác sĩ vắng khách", idleSpecialty.Id);
        var moderate = await DoctorAsync(db, "Bác sĩ vừa phải", moderateSpecialty.Id);
        var day = new DateOnly(2013, 3, 4);

        for (var i = 0; i < 6; i++)
            await AppointmentAsync(db, facility, patient.Id, day, new TimeOnly(8, i), i < 4 ? AppointmentStatus.NoShow : AppointmentStatus.Completed,
                moderate.Id, absentSpecialty.Id);
        for (var i = 0; i < 20; i++)
            await AppointmentAsync(db, facility, patient.Id, day.AddDays(1), new TimeOnly(14, i), AppointmentStatus.Completed, moderate.Id, moderateSpecialty.Id);
        for (var i = 0; i < 14; i++)
            db.AppointmentSlots.Add(new AppointmentSlot { DoctorId = moderate.Id, SlotDate = day.AddDays(2), StartTime = new TimeOnly(15, i), EndTime = new TimeOnly(15, 30 + i) });
        for (var i = 0; i < 10; i++)
        {
            if (i < 9)
                await AppointmentAsync(db, facility, patient.Id, day.AddDays(3), new TimeOnly(9, i), AppointmentStatus.Completed, busy.Id, busySpecialty.Id);
            else
                db.AppointmentSlots.Add(new AppointmentSlot { DoctorId = busy.Id, SlotDate = day.AddDays(3), StartTime = new TimeOnly(9, i), EndTime = new TimeOnly(9, 30 + i) });
        }
        await AppointmentAsync(db, facility, patient.Id, day.AddDays(4), new TimeOnly(10, 0), AppointmentStatus.Completed, idle.Id, idleSpecialty.Id);
        for (var i = 1; i < 12; i++)
            db.AppointmentSlots.Add(new AppointmentSlot { DoctorId = idle.Id, SlotDate = day.AddDays(4), StartTime = new TimeOnly(10, i), EndTime = new TimeOnly(10, 30 + i) });

        for (var i = 0; i < 3; i++)
        {
            var cancelled = await AppointmentAsync(db, facility, patient.Id, day.AddDays(5), new TimeOnly(11, i), AppointmentStatus.Cancelled,
                moderate.Id, absentSpecialty.Id);
            db.AppointmentHistories.Add(new AppointmentHistory
            {
                AppointmentId = cancelled.Id, Action = AppointmentHistoryAction.Cancelled, OldStatus = AppointmentStatus.Pending,
                NewStatus = AppointmentStatus.Cancelled, Note = PendingAppointmentExpiryRule.Reason,
                CreatedAt = clock.ConvertVietnamToUtc(day.AddDays(5).ToDateTime(new TimeOnly(11, 30)))
            });
        }
        var staffCancelled = await AppointmentAsync(db, facility, patient.Id, day.AddDays(6), new TimeOnly(11, 0), AppointmentStatus.Cancelled,
            moderate.Id, absentSpecialty.Id);
        db.AppointmentHistories.Add(new AppointmentHistory
        {
            AppointmentId = staffCancelled.Id, Action = AppointmentHistoryAction.Cancelled, OldStatus = AppointmentStatus.Pending,
            NewStatus = AppointmentStatus.Cancelled, Note = "Bệnh nhân báo bận", PerformedByUserId = ReceptionistId,
            CreatedAt = clock.ConvertVietnamToUtc(day.AddDays(6).ToDateTime(new TimeOnly(11, 30)))
        });

        await VisitAsync(db, facility, patient.Id, day, VisitStatus.InConsultation, Doctor2EntityId);
        await VisitAsync(db, facility, patient.Id, day.AddDays(1), VisitStatus.ResultsReady, Doctor2EntityId);
        await VisitAsync(db, facility, patient.Id, day, VisitStatus.InConsultation, DoctorEntityId);
        await VisitAsync(db, facility, patient.Id, day, VisitStatus.Completed, DoctorEntityId);
        await db.SaveChangesAsync();
    }

    private static Specialty Specialty(AppDbContext db, string name) =>
        db.Specialties.Add(new Specialty { SpecialtyCode = Code("SP"), Name = name, IsActive = true }).Entity;

    private static async Task<Doctor> DoctorAsync(AppDbContext db, string name, long specialty)
    {
        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(), UserName = $"{Guid.NewGuid():N}@test.com", Email = $"{Guid.NewGuid():N}@test.com", PhoneNumber = $"09{Random.Shared.Next(10000000, 99999999)}", FullName = name, IsActive = true
        };
        db.Users.Add(user);
        var doctor = new Doctor { UserId = user.Id, IsActive = true };
        doctor.DoctorSpecialties.Add(new DoctorSpecialty { SpecialtyId = specialty, IsPrimary = true });
        db.Doctors.Add(doctor);
        await db.SaveChangesAsync();
        return doctor;
    }
}
