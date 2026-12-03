using ClinicManagement.Application.Common.Constants;
using ClinicManagement.Application.Common.Interfaces;
using ClinicManagement.Domain.Entities;
using ClinicManagement.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace ClinicManagement.Infrastructure.Persistence.Survey;

internal sealed record SurveyDoctor(Doctor Doctor, int Index, string Email, Guid UserId, Specialty Primary, Specialty? Secondary);

internal sealed class SurveyBooking
{
    public required SurveyDoctor Doctor { get; init; }
    public required Specialty Specialty { get; init; }
    public required AppointmentSlot Slot { get; init; }
    public required Patient Patient { get; init; }
    public required SurveyCase Case { get; init; }
    public AppointmentStatus Status { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime? ConfirmedAtUtc { get; set; }
    public DateTime? CheckedInAtUtc { get; set; }
    public DateTime? ConsultationAtUtc { get; set; }
    public DateTime? OrderedAtUtc { get; set; }
    public DateTime? ResultAtUtc { get; set; }
    public DateTime? CompletedAtUtc { get; set; }
    public DateTime? CancelledAtUtc { get; set; }
    public bool Dispensed { get; set; }
    public long ChangeRequestId { get; set; }
    public int QueueNumber { get; set; }
    public long InvoiceId { get; set; }
    public bool IsHistory { get; init; }
    public bool IsSpecial { get; init; }
    public bool Ordered { get; set; }
    public bool Prescribed { get; set; }
    public AppointmentChangeRequestType? Change { get; set; }
    public AppointmentSlot? RequestedSlot { get; set; }
    public DateTime? ChangeAtUtc { get; set; }
    public long AppointmentId { get; set; }
    public string ShortCode { get; set; } = string.Empty;
    public long VisitId { get; set; }
    public long? OrderItemId { get; set; }
    public long? PrescriptionId { get; set; }
    public DateTime SlotStartVn => Slot.SlotDate.ToDateTime(Slot.StartTime);
}

internal sealed class SurveyState
{
    public required AppDbContext Db { get; init; }
    public required IDateTimeProvider Clock { get; init; }
    public Random Rng { get; } = new(SurveyDatasetSeed.RandomSeed);
    public required DateTime NowVn { get; init; }
    public DateOnly Today => DateOnly.FromDateTime(NowVn);
    public required Facility Facility { get; init; }
    public required List<Department> Departments { get; init; }
    public required List<SurveyDoctor> Doctors { get; init; }
    public List<Patient> Patients { get; set; } = [];
    public List<AppointmentSlot> Slots { get; set; } = [];
    public List<SurveyBooking> Bookings { get; } = [];
    public HashSet<long> BookedSlots { get; } = [];
    public HashSet<(long PatientId, DateOnly Date)> PatientDays { get; } = [];
    public required Guid Admin { get; init; }
    public required Guid Reception { get; init; }
    public required Guid[] Receptionists { get; init; }
    public required Guid Technician { get; init; }
    public required Guid Pharmacist { get; init; }

    public Patient MainPatient => Patients.Single(p => p.Email == "patient@cliniccare.local");
    public Patient LockedPatient => Patients.Single(p => p.Email == "patient.07@cliniccare.local");
    public SurveyDoctor MainDoctor => Doctors[0];

    public DateTime Utc(DateTime vietnam) => Clock.ConvertVietnamToUtc(vietnam);
    public DateTime Vn(DateTime utc) => Clock.ConvertUtcToVietnam(utc);
    public Department DepartmentOf(Specialty specialty) =>
        Departments.FirstOrDefault(d => d.SpecialtyId == specialty.Id) ?? Departments.First(d => d.Code == "KKB");

    public static async Task<SurveyState> LoadAsync(AppDbContext db, IDateTimeProvider clock, CancellationToken ct)
    {
        var facility = await db.Facilities.AsNoTracking().SingleAsync(f => f.Code == "CS01", ct);
        var users = await db.Users.AsNoTracking().Where(u => u.Email != null && u.Email.EndsWith("@cliniccare.local"))
            .ToDictionaryAsync(u => u.Email!, u => u.Id, ct);
        var doctorRows = await db.Doctors.AsNoTracking().Include(d => d.DoctorSpecialties).ThenInclude(ds => ds.Specialty)
            .Where(d => d.IsActive).ToListAsync(ct);
        var emails = users.ToDictionary(pair => pair.Value, pair => pair.Key);
        var doctors = doctorRows.Where(d => emails.ContainsKey(d.UserId))
            .OrderBy(d => emails[d.UserId] == "doctor@cliniccare.local" ? 0 : 1).ThenBy(d => emails[d.UserId], StringComparer.Ordinal)
            .Select((d, index) => new SurveyDoctor(d, index, emails[d.UserId], d.UserId,
                d.DoctorSpecialties.First(ds => ds.IsPrimary).Specialty,
                d.DoctorSpecialties.FirstOrDefault(ds => !ds.IsPrimary)?.Specialty))
            .ToList();
        if (doctors.Count == 0 || doctors[0].Email != "doctor@cliniccare.local")
            throw new InvalidOperationException("Thiếu dữ liệu nền: chưa có tài khoản doctor@cliniccare.local.");
        var receptionists = await (from role in db.Roles
                                   join link in db.UserRoles on role.Id equals link.RoleId
                                   where role.Name == RoleNames.Receptionist
                                   select link.UserId).ToArrayAsync(ct);
        return new SurveyState
        {
            Db = db, Clock = clock, NowVn = clock.VietnamNow, Facility = facility,
            Departments = await db.Departments.AsNoTracking().Where(d => d.FacilityId == facility.Id && d.IsActive).OrderBy(d => d.Id).ToListAsync(ct),
            Doctors = doctors,
            Patients = await db.Patients.AsNoTracking().OrderBy(p => p.Id).ToListAsync(ct),
            Admin = users["admin@cliniccare.local"], Reception = users["reception@cliniccare.local"], Receptionists = receptionists,
            Technician = users["technician@cliniccare.local"], Pharmacist = users["pharmacist@cliniccare.local"]
        };
    }
}

public sealed record SurveyDatasetSummary(
    int Patients, IReadOnlyDictionary<string, int> AppointmentsByStatus, int Visits, decimal RevenueThisMonth,
    decimal RevenuePreviousMonth, decimal RevenueThisWeek, int FutureSlots, int FutureConfirmed, int PendingConfirmations,
    int PendingChangeRequests, int DoctorQueueToday, int PendingLeaveRequests, int UnreadNotifications)
{
    internal static async Task<SurveyDatasetSummary> ReadAsync(AppDbContext db, IDateTimeProvider clock, CancellationToken ct)
    {
        var now = clock.VietnamNow;
        var today = DateOnly.FromDateTime(now);
        var month = new DateTime(today.Year, today.Month, 1);
        var week = today.AddDays(-(((int)today.DayOfWeek + 6) % 7)).ToDateTime(TimeOnly.MinValue);
        async Task<decimal> RevenueAsync(DateTime fromVn, DateTime toVn)
        {
            var from = clock.ConvertVietnamToUtc(fromVn);
            var to = clock.ConvertVietnamToUtc(toVn);
            return await db.Payments.Where(p => p.Status == PaymentStatus.Succeeded && p.ReceivedAtUtc >= from && p.ReceivedAtUtc < to)
                .SumAsync(p => (decimal?)p.Amount, ct) ?? 0;
        }
        var nowTime = TimeOnly.FromDateTime(now);
        var future = db.AppointmentSlots.Where(s => s.SlotDate > today || (s.SlotDate == today && s.StartTime > nowTime));
        var doctor = await db.Doctors.Where(d => db.Users.Any(u => u.Id == d.UserId && u.Email == "doctor@cliniccare.local"))
            .Select(d => d.Id).SingleAsync(ct);
        var statuses = await db.Appointments.GroupBy(a => a.Status).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct);
        return new SurveyDatasetSummary(
            await db.Patients.CountAsync(ct),
            statuses.OrderBy(s => s.Key).ToDictionary(s => s.Key.ToString(), s => s.Count),
            await db.PatientVisits.CountAsync(ct),
            await RevenueAsync(month, now.AddMinutes(1)),
            await RevenueAsync(month.AddMonths(-1), month),
            await RevenueAsync(week, now.AddMinutes(1)),
            await future.CountAsync(ct),
            await db.Appointments.CountAsync(a => a.Status == AppointmentStatus.Confirmed &&
                (a.AppointmentDate > today || (a.AppointmentDate == today && a.StartTime > nowTime)), ct),
            await db.Appointments.CountAsync(a => a.Status == AppointmentStatus.Pending, ct),
            await db.AppointmentChangeRequests.CountAsync(r => r.Status == AppointmentChangeRequestStatus.Pending, ct),
            await db.PatientVisits.CountAsync(v => v.AssignedDoctorId == doctor && v.VisitDate == today && v.Status == VisitStatus.WaitingForDoctor, ct),
            await db.DoctorLeaveRequests.CountAsync(r => r.Status == DoctorLeaveRequestStatus.Pending, ct),
            await db.Notifications.CountAsync(n => !n.IsRead, ct));
    }
}
