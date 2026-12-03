using ClinicManagement.Application.Common.Interfaces;
using ClinicManagement.Application.Mpi.Interfaces;
using ClinicManagement.Domain.Entities;
using ClinicManagement.Domain.Enums;
using ClinicManagement.Infrastructure.Authentication;
using ClinicManagement.Infrastructure.Identity;
using ClinicManagement.Infrastructure.Schedules;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace ClinicManagement.Infrastructure.Persistence.Survey;

/// <summary>
/// Realistic, reproducible dataset for the user survey: about 80 patients, eight weeks of standard-hour history,
/// a live queue today and two weeks of bookings. Runs once per database and only in Development with
/// <see cref="ConfigurationKey"/> enabled.
/// </summary>
public static partial class SurveyDatasetSeed
{
    public const string ConfigurationKey = "DemoSeed:SurveyDataset";
    public const string MarkerAction = "InitializeSurveyDataset";
    public const int HistoryDays = 56;
    public const int UpcomingDays = 14;
    public const int TargetPatientCount = 80;
    public const int RandomSeed = 20261203;

    public static void EnsureAllowed(IHostEnvironment environment, IConfiguration configuration)
    {
        if (!environment.IsDevelopment())
            throw new InvalidOperationException("Bộ dữ liệu khảo sát chỉ được chạy ở môi trường Development.");
        if (!configuration.GetValue<bool>(ConfigurationKey))
            throw new InvalidOperationException($"Bộ dữ liệu khảo sát chưa được bật. Đặt {ConfigurationKey}=true để chạy.");
    }

    /// <summary>Migrates an empty database, runs the existing master seed, then adds the survey dataset.</summary>
    public static async Task<SurveyDatasetSummary> SeedFreshDatabaseAsync(IServiceProvider services, CancellationToken ct = default)
    {
        EnsureAllowed(services.GetRequiredService<IHostEnvironment>(), services.GetRequiredService<IConfiguration>());
        var db = services.GetRequiredService<AppDbContext>();
        await db.Database.MigrateAsync(ct);
        await RoleSeeder.SeedRolesAsync(services);
        await DevelopmentDataSeeder.SeedMasterDataAsync(services);
        var pharmacist = await db.Users.Where(u => u.Email == "pharmacist@cliniccare.local").Select(u => u.Id).SingleAsync(ct);
        await MedicineBatchDevelopmentSeed.SeedAsync(db, services.GetRequiredService<IDateTimeProvider>(), pharmacist, true);
        return await SeedAsync(services, ct);
    }

    public static async Task<SurveyDatasetSummary> SeedAsync(IServiceProvider services, CancellationToken ct = default)
    {
        EnsureAllowed(services.GetRequiredService<IHostEnvironment>(), services.GetRequiredService<IConfiguration>());
        var db = services.GetRequiredService<AppDbContext>();
        var clock = services.GetRequiredService<IDateTimeProvider>();
        if (db.OperatingHours.IsTwentyFourSeven)
            throw new InvalidOperationException("Bộ dữ liệu khảo sát chỉ dùng giờ làm việc chuẩn, không dùng chế độ ca 24/7.");
        if (await db.SystemAuditLogs.AnyAsync(l => l.Action == MarkerAction, ct))
            throw new InvalidOperationException("Cơ sở dữ liệu đã có bộ dữ liệu khảo sát; không chạy lại để tránh nhân đôi dữ liệu.");

        var state = await SurveyState.LoadAsync(db, clock, ct);
        await AddPatientsAsync(state, services.GetService<IMrnGenerator>(), ct);
        await BuildRosterAsync(state, ct);
        await DevelopmentSpecialtyCoverageSeed.EnsureAsync(db, clock, ct, operatingHours: ClinicOperatingHoursPolicy.Standard);

        PlanLockedPatient(state);
        PlanMainPatient(state);
        PlanTodayQueue(state);
        PlanHistory(state);
        AssignHistoryOutcomes(state);
        PlanUpcoming(state);

        await WriteAppointmentsAsync(state, ct);
        await WriteVisitsAsync(state, ct);
        await WriteDiagnosticsAsync(state, ct);
        await WritePrescriptionsAsync(state, ct);
        await WriteBillingAsync(state, ct);
        await WriteChangeRequestsAsync(state, ct);
        await WriteLeaveRequestsAsync(state, ct);
        await BalanceStockAsync(state, ct);
        await WriteNotificationsAsync(state, ct);
        await WriteAuditLogsAsync(state, ct);

        db.SystemAuditLogs.Add(new SystemAuditLog
        {
            UserId = state.Admin, Action = MarkerAction, EntityName = "DevelopmentData", EntityId = $"survey-{state.Today:yyyyMMdd}",
            Description = $"Khởi tạo bộ dữ liệu khảo sát ngày {state.Today:dd/MM/yyyy}", CreatedAt = clock.UtcNow
        });
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
        return await SurveyDatasetSummary.ReadAsync(db, clock, ct);
    }

    internal static IReadOnlyList<(TimeOnly Start, TimeOnly End)> RosterShifts(int doctorIndex, DateOnly date)
    {
        var standard = ClinicOperatingHoursPolicy.Standard.GetSeedShifts(date);
        if (standard.Count <= 1 || doctorIndex == 0) return standard;
        // Other doctors keep every morning and one afternoon a week, like a part-time specialist roster.
        return date.DayOfWeek == (DayOfWeek)(1 + doctorIndex % 5) ? standard : [standard[0]];
    }

    private static async Task AddPatientsAsync(SurveyState state, IMrnGenerator? generator, CancellationToken ct)
    {
        var db = state.Db;
        var phones = (await db.Patients.Select(p => p.PhoneNumber).Where(p => p != null).ToListAsync(ct))
            .Concat(await db.Users.Select(u => u.PhoneNumber).Where(p => p != null).ToListAsync(ct))
            .ToHashSet()!;
        var missing = Math.Max(0, TargetPatientCount - state.Patients.Count);
        string[] prefixes = ["090", "091", "093", "094", "096", "097", "098", "032", "033", "035", "037", "038", "070", "076", "077", "079", "081", "083", "085", "088"];
        foreach (var (name, gender, age) in SurveyCatalog.People.Take(missing))
        {
            string phone;
            do phone = prefixes[state.Rng.Next(prefixes.Length)] + state.Rng.Next(0, 10_000_000).ToString("D7");
            while (!phones.Add(phone));
            var index = state.Patients.Count;
            var birth = state.Today.AddYears(-age).AddDays(-state.Rng.Next(20, 340));
            db.Patients.Add(new Patient
            {
                FullName = name, Gender = gender, DateOfBirth = birth, PhoneNumber = phone,
                Address = SurveyCatalog.Address(index),
                MedicalRecordNumber = generator != null ? await generator.GenerateNextMrnAsync(ct) : $"BN-{state.Today.Year}-{5001 + index:D6}"
            });
            // Saved one at a time so the BN display codes follow registration order.
            await db.SaveChangesAsync(ct);
        }
        state.Patients = await db.Patients.AsNoTracking().OrderBy(p => p.Id).ToListAsync(ct);
    }

    private static async Task BuildRosterAsync(SurveyState state, CancellationToken ct)
    {
        var db = state.Db;
        var first = state.Today.AddDays(-HistoryDays);
        var last = state.Today.AddDays(UpcomingDays - 1);
        var existing = await db.DoctorWorkSchedules.Where(s => s.WorkDate >= first && s.WorkDate <= last)
            .Select(s => new { s.DoctorId, s.WorkDate }).ToListAsync(ct);
        var scheduled = existing.Select(s => (s.DoctorId, s.WorkDate)).ToHashSet();
        var slotKeys = (await db.AppointmentSlots.Where(s => s.SlotDate >= first && s.SlotDate <= last)
            .Select(s => new { s.DoctorId, s.SlotDate, s.StartTime }).ToListAsync(ct))
            .Select(s => (s.DoctorId, s.SlotDate, s.StartTime)).ToHashSet();
        foreach (var doctor in state.Doctors)
        for (var date = first; date <= last; date = date.AddDays(1))
        {
            if (!ClinicOperatingHoursPolicy.Standard.IsOpen(date) || scheduled.Contains((doctor.Doctor.Id, date))) continue;
            foreach (var (start, end) in RosterShifts(doctor.Index, date))
            {
                db.DoctorWorkSchedules.Add(new DoctorWorkSchedule { DoctorId = doctor.Doctor.Id, WorkDate = date, StartTime = start, EndTime = end });
                for (var time = start; time < end; time = time.AddMinutes(30))
                    if (slotKeys.Add((doctor.Doctor.Id, date, time)))
                        db.AppointmentSlots.Add(new AppointmentSlot { DoctorId = doctor.Doctor.Id, SlotDate = date, StartTime = time, EndTime = time.AddMinutes(30) });
            }
        }
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
        var slots = await db.AppointmentSlots.AsNoTracking().Where(s => s.SlotDate >= first && s.SlotDate <= last).ToListAsync(ct);
        state.Slots = slots.OrderBy(s => s.SlotDate).ThenBy(s => s.StartTime).ThenBy(s => s.DoctorId).ToList();
    }
}
