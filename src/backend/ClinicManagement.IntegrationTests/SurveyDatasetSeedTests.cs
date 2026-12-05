using System.Text.RegularExpressions;
using ClinicManagement.Api;
using ClinicManagement.Application.Common.Expiry;
using ClinicManagement.Application.Common.Interfaces;
using ClinicManagement.Application.Mpi.Interfaces;
using ClinicManagement.Domain.Enums;
using ClinicManagement.Infrastructure.Expiry;
using ClinicManagement.Infrastructure.Identity;
using ClinicManagement.Infrastructure.Mpi;
using ClinicManagement.Infrastructure.Persistence;
using ClinicManagement.Infrastructure.Persistence.Survey;
using ClinicManagement.Infrastructure.Pharmacy;
using ClinicManagement.Infrastructure.Schedules;
using ClinicManagement.Infrastructure.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;

namespace ClinicManagement.IntegrationTests;

public sealed class SurveyDatasetSeedTests
{
    // Thursday 03/12/2026 10:00 in Vietnam: inside the morning shift, two days into the month.
    private static readonly DateTime NowUtc = new(2026, 12, 3, 3, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task Survey_dataset_is_realistic_inside_working_hours_and_cannot_run_twice()
    {
        Assert.True(await SqlServerTestHelper.IsSqlServerAvailableAsync());
        var database = $"ClinicSurveySeed_{Guid.NewGuid():N}";
        var connection = SqlServerTestHelper.GetTestDatabaseConnectionString(database);
        try
        {
            await using var provider = Services(connection, Environments.Development, enabled: true);
            using (var scope = provider.CreateScope())
                await SurveyDatasetSeed.SeedFreshDatabaseAsync(scope.ServiceProvider);

            using var check = provider.CreateScope();
            var db = check.ServiceProvider.GetRequiredService<AppDbContext>();
            var clock = check.ServiceProvider.GetRequiredService<IDateTimeProvider>();
            var today = clock.VietnamToday;
            var now = clock.VietnamNow;

            await AssertWorkingHoursAsync(db);
            await AssertOutcomesAsync(db, today);
            await AssertRevenueAsync(db, clock, today);
            await AssertShortCodesAsync(db);
            await AssertWorkloadAsync(db, clock, today, now);

            var before = await db.Appointments.CountAsync();
            using (var again = provider.CreateScope())
                await Assert.ThrowsAsync<InvalidOperationException>(() => SurveyDatasetSeed.SeedAsync(again.ServiceProvider));
            Assert.Equal(before, await db.Appointments.CountAsync());
            Assert.True(await SurveyDatabaseCommand.DatabaseExistsAsync(new SqlConnectionStringBuilder(connection)));
        }
        finally
        {
            await SqlServerTestHelper.DropDatabaseAsync(database);
        }
    }

    [Theory]
    [InlineData("Production", true)]
    [InlineData("Staging", true)]
    [InlineData("Development", false)]
    public async Task Survey_dataset_refuses_outside_development_or_without_its_flag(string environment, bool enabled)
    {
        await using var provider = Services("Server=(localdb)\\mssqllocaldb;Database=ClinicCare_QA_Survey_Never;Trusted_Connection=True", environment, enabled);
        using var scope = provider.CreateScope();
        await Assert.ThrowsAsync<InvalidOperationException>(() => SurveyDatasetSeed.SeedFreshDatabaseAsync(scope.ServiceProvider));
        await Assert.ThrowsAsync<InvalidOperationException>(() => SurveyDatasetSeed.SeedAsync(scope.ServiceProvider));
    }

    [Theory]
    [InlineData("Production", true, "ClinicCare_QA_Survey_20261203")]
    [InlineData("Development", false, "ClinicCare_QA_Survey_20261203")]
    [InlineData("Development", true, "ClinicCare_QA_Manual_20261125")]
    [InlineData("Development", true, "ClinicManagementDb")]
    [InlineData("Development", true, "ClinicCare_QA_Survey_2026")]
    public void Survey_database_command_refuses_unsafe_targets(string environment, bool enabled, string database) =>
        Assert.Throws<InvalidOperationException>(() => SurveyDatabaseCommand.Validate(environment, enabled,
            $"Server=(localdb)\\mssqllocaldb;Database={database};Trusted_Connection=True"));

    [Fact]
    public void Survey_database_command_accepts_only_a_dated_survey_database_in_development()
    {
        var target = SurveyDatabaseCommand.Validate("Development", true, "Server=(localdb)\\mssqllocaldb;Database=ClinicCare_QA_Survey_20261203;Trusted_Connection=True");
        Assert.Equal("ClinicCare_QA_Survey_20261203", target.InitialCatalog);
    }

    private static async Task AssertWorkingHoursAsync(AppDbContext db)
    {
        var hours = ClinicOperatingHoursPolicy.Standard;
        bool Inside(DateOnly date, TimeOnly start, TimeOnly end) =>
            hours.GetSeedShifts(date).Any(shift => shift.Start <= start && end <= shift.End);

        var slots = await db.AppointmentSlots.AsNoTracking().Select(s => new { s.DoctorId, s.SlotDate, s.StartTime, s.EndTime }).ToListAsync();
        Assert.NotEmpty(slots);
        Assert.All(slots, s => Assert.True(Inside(s.SlotDate, s.StartTime, s.EndTime), $"Slot {s.SlotDate} {s.StartTime}-{s.EndTime} ngoài giờ"));
        foreach (var day in slots.GroupBy(s => (s.DoctorId, s.SlotDate)))
        {
            var ordered = day.OrderBy(s => s.StartTime).ToList();
            for (var i = 1; i < ordered.Count; i++)
                Assert.True(ordered[i - 1].EndTime <= ordered[i].StartTime, $"Slot chồng nhau: bác sĩ {day.Key.DoctorId} ngày {day.Key.SlotDate}");
        }
        var schedules = await db.DoctorWorkSchedules.AsNoTracking().ToListAsync();
        Assert.All(schedules, s => Assert.True(Inside(s.WorkDate, s.StartTime, s.EndTime), $"Ca {s.WorkDate} {s.StartTime}-{s.EndTime} ngoài giờ"));
        var appointments = await db.Appointments.AsNoTracking().Select(a => new { a.AppointmentDate, a.StartTime, a.EndTime }).ToListAsync();
        Assert.All(appointments, a => Assert.True(Inside(a.AppointmentDate, a.StartTime, a.EndTime), $"Lịch {a.AppointmentDate} {a.StartTime} ngoài giờ"));
    }

    private static async Task AssertOutcomesAsync(AppDbContext db, DateOnly today)
    {
        var past = await db.Appointments.AsNoTracking().Where(a => a.AppointmentDate < today)
            .Select(a => new { a.Status, a.Specialty.SpecialtyCode }).ToListAsync();
        Assert.True(past.Count > 300, $"Lịch sử quá ít: {past.Count}");
        double Share(AppointmentStatus status) => past.Count(a => a.Status == status) / (double)past.Count;
        Assert.InRange(Share(AppointmentStatus.Completed), 0.70, 0.80);
        Assert.InRange(Share(AppointmentStatus.NoShow), 0.08, 0.12);
        Assert.InRange(Share(AppointmentStatus.Cancelled), 0.10, 0.15);
        var noShows = past.Where(a => a.Status == AppointmentStatus.NoShow).GroupBy(a => a.SpecialtyCode).Select(g => g.Count()).ToList();
        Assert.True(noShows.Max() >= 2 * noShows.Min(), "Vắng mặt cần phân bố không đều giữa các khoa");

        var monthStart = new DateOnly(today.Year, today.Month, 1);
        var monthNoShows = await db.Appointments.AsNoTracking().Where(a => a.Status == AppointmentStatus.NoShow && a.AppointmentDate >= monthStart)
            .GroupBy(a => a.SpecialtyId).Select(g => g.Count()).OrderByDescending(c => c).ToListAsync();
        Assert.True(monthNoShows.Count >= 2 && monthNoShows[0] > monthNoShows[1], "Tháng này cần một khoa vắng mặt nhiều nhất rõ ràng");
        var monthPast = await db.Appointments.AsNoTracking().Where(a => a.AppointmentDate >= monthStart && a.AppointmentDate < today)
            .Select(a => a.Status).ToListAsync();
        Assert.InRange(monthPast.Count(s => s == AppointmentStatus.NoShow) / (double)monthPast.Count, 0.05, 0.15);

        var completedWithoutRecord = await db.Appointments.CountAsync(a => a.Status == AppointmentStatus.Completed &&
            (a.PatientVisit == null || a.PatientVisit.VisitSummary == null || a.PatientVisit.VitalSigns == null ||
             !db.Invoices.Any(i => i.AppointmentId == a.Id && i.Status == InvoiceStatus.Paid &&
                 i.Payments.Any(p => p.Status == PaymentStatus.Succeeded))));
        Assert.Equal(0, completedWithoutRecord);
        Assert.True(await db.DiagnosticOrders.CountAsync() > 0);
        Assert.True(await db.Prescriptions.CountAsync() > 0);
        Assert.True(await db.HealthPackageRegistrations.CountAsync(r => db.Invoices.Any(i => i.HealthPackageRegistrationId == r.Id)) > 0);
    }

    private static async Task AssertRevenueAsync(AppDbContext db, IDateTimeProvider clock, DateOnly today)
    {
        async Task<decimal> Revenue(DateOnly from, DateOnly to)
        {
            var start = clock.ConvertVietnamToUtc(from.ToDateTime(TimeOnly.MinValue));
            var end = clock.ConvertVietnamToUtc(to.ToDateTime(TimeOnly.MinValue));
            return await db.Payments.Where(p => p.Status == PaymentStatus.Succeeded && p.ReceivedAtUtc >= start && p.ReceivedAtUtc < end)
                .SumAsync(p => (decimal?)p.Amount) ?? 0;
        }
        var month = new DateOnly(today.Year, today.Month, 1);
        var week = today.AddDays(-(((int)today.DayOfWeek + 6) % 7));
        var thisMonth = await Revenue(month, today.AddDays(1));
        var lastMonth = await Revenue(month.AddMonths(-1), month);
        Assert.True(await Revenue(week, today.AddDays(1)) > 0);
        Assert.True(thisMonth > 0);
        Assert.True(lastMonth > 2 * thisMonth, $"Doanh thu tháng trước {lastMonth} cần khác rõ tháng này {thisMonth}");

        var withoutDepartment = await db.Payments.AsNoTracking().Where(p => p.Status == PaymentStatus.Succeeded &&
                p.Invoice.PatientVisit == null &&
                (p.Invoice.Appointment == null || p.Invoice.Appointment.PatientVisit == null) &&
                (p.Invoice.HealthPackageRegistration == null || !p.Invoice.HealthPackageRegistration.PatientVisits.Any()))
            .Select(p => p.Invoice.InvoiceCode).ToListAsync();
        Assert.True(withoutDepartment.Count == 0, "Giao dịch thành công thiếu khoa: " + string.Join(", ", withoutDepartment));
        var packageVisits = await db.PatientVisits.AsNoTracking().Where(v => v.HealthPackageRegistrationId != null)
            .Select(v => new { v.ArrivalType, v.Status, v.VisitDate, v.HealthPackageRegistration!.PreferredDate }).ToListAsync();
        Assert.NotEmpty(packageVisits);
        Assert.All(packageVisits, v => Assert.True(v.ArrivalType == VisitArrivalType.HealthPackage && v.Status == VisitStatus.Completed &&
            v.VisitDate == v.PreferredDate, $"Lượt khám gói ngày {v.VisitDate} không khớp đăng ký"));
    }

    private static async Task AssertShortCodesAsync(AppDbContext db)
    {
        static void Unique(string prefix, IReadOnlyCollection<string?> codes)
        {
            Assert.NotEmpty(codes);
            Assert.All(codes, code => Assert.Matches(new Regex($"^{prefix}\\d{{4,}}$"), code ?? string.Empty));
            Assert.Equal(codes.Count, codes.Distinct().Count());
        }
        Unique("BN", await db.Patients.Select(x => x.ShortCode).ToListAsync());
        Unique("LH", await db.Appointments.Select(x => x.ShortCode).ToListAsync());
        Unique("LK", await db.PatientVisits.Select(x => x.ShortCode).ToListAsync());
        Unique("HD", await db.Invoices.Select(x => x.ShortCode).ToListAsync());
        Unique("TT", await db.Payments.Select(x => x.ShortCode).ToListAsync());
        Unique("DT", await db.Prescriptions.Select(x => x.ShortCode).ToListAsync());
        Unique("CL", await db.DiagnosticOrders.Select(x => x.ShortCode).ToListAsync());
        Unique("DK", await db.HealthPackageRegistrations.Select(x => x.ShortCode).ToListAsync());

        // Codes follow booking order, like the live sequence.
        var appointments = await db.Appointments.AsNoTracking()
            .Select(a => new { a.ShortCode, Created = a.Histories.Min(h => h.CreatedAt) }).ToListAsync();
        var byCode = appointments.OrderBy(a => int.Parse(a.ShortCode![2..])).Select(a => a.Created).ToList();
        Assert.Equal(byCode.Order().ToList(), byCode);

        var patients = await db.Patients.AsNoTracking().ToListAsync();
        Assert.Equal(SurveyDatasetSeed.TargetPatientCount, patients.Count);
        Assert.Equal(patients.Count, patients.Select(p => p.PhoneNumber).Distinct().Count());
        Assert.Contains(patients, p => p.Gender == Gender.Male);
        Assert.Contains(patients, p => p.Gender == Gender.Female);
        Assert.Contains(patients, p => p.DateOfBirth > new DateOnly(2014, 1, 1));
        Assert.Contains(patients, p => p.DateOfBirth < new DateOnly(1960, 1, 1));
    }

    private static async Task AssertWorkloadAsync(AppDbContext db, IDateTimeProvider clock, DateOnly today, DateTime now)
    {
        var time = TimeOnly.FromDateTime(now);
        var horizon = today.AddDays(SurveyDatasetSeed.UpcomingDays);
        var futureSlots = await db.AppointmentSlots.CountAsync(s => (s.SlotDate > today || (s.SlotDate == today && s.StartTime > time)) && s.SlotDate < horizon);
        var confirmed = await db.Appointments.CountAsync(a => a.Status == AppointmentStatus.Confirmed &&
            (a.AppointmentDate > today || (a.AppointmentDate == today && a.StartTime > time)));
        Assert.InRange(confirmed / (double)futureSlots, 0.40, 0.60);

        var pending = await db.Appointments.AsNoTracking().Where(a => a.Status == AppointmentStatus.Pending).ToListAsync();
        Assert.InRange(pending.Count, 4, 6);
        Assert.All(pending, a => Assert.True(a.AppointmentDate.ToDateTime(a.StartTime) > now));
        Assert.InRange(pending.Count(a => a.AppointmentDate == today), 1, 2);
        Assert.InRange(await db.AppointmentChangeRequests.CountAsync(r => r.Status == AppointmentChangeRequestStatus.Pending), 2, 3);
        Assert.True(await db.AppointmentChangeRequests.AnyAsync(r => r.Status == AppointmentChangeRequestStatus.Pending &&
            r.RequestType == AppointmentChangeRequestType.Reschedule && r.RequestedSlotId != null && r.Appointment.Status == AppointmentStatus.PendingReschedule));
        Assert.True(await db.AppointmentChangeRequests.AnyAsync(r => r.Status == AppointmentChangeRequestStatus.Pending &&
            r.RequestType == AppointmentChangeRequestType.Cancellation && r.Appointment.Status == AppointmentStatus.PendingCancellation));

        var nowUtc = clock.UtcNow;
        var audit = await db.SystemAuditLogs.AsNoTracking().Where(l => l.EntityName != "DevelopmentData").ToListAsync();
        Assert.InRange(audit.Count, 30, 150);
        Assert.Subset(audit.Select(l => l.Action).ToHashSet(), new HashSet<string>
            { "CreateAppointment", "ConfirmAppointment", "CheckInPatient", "COMPLETE_CONSULTATION", "CREATE_INVOICE", "PROCESS_PAYMENT", "RequestAppointmentReschedule" });
        Assert.All(audit, l => Assert.True(l.UserId != null && l.CreatedAt <= nowUtc && !string.IsNullOrWhiteSpace(l.Description)));
        Assert.True(audit.Max(l => l.CreatedAt) - audit.Min(l => l.CreatedAt) > TimeSpan.FromDays(42), "Nhật ký cần trải dài 8 tuần lịch sử");

        var doctor = await db.Doctors.Where(d => db.Users.Any(u => u.Id == d.UserId && u.Email == "doctor@cliniccare.local")).Select(d => d.Id).SingleAsync();
        Assert.InRange(await db.PatientVisits.CountAsync(v => v.AssignedDoctorId == doctor && v.VisitDate == today && v.Status == VisitStatus.WaitingForDoctor), 3, 5);
        Assert.Equal(0, await db.PatientVisits.CountAsync(v => v.VisitDate < today &&
            v.Status != VisitStatus.Completed && v.Status != VisitStatus.Cancelled && v.Status != VisitStatus.NoShow));
        Assert.Equal(0, await db.Appointments.CountAsync(a => a.AppointmentDate < today &&
            (a.Status == AppointmentStatus.CheckedIn || a.Status == AppointmentStatus.InConsultation || a.Status == AppointmentStatus.Confirmed)));

        Assert.InRange(await db.DoctorLeaveRequests.CountAsync(r => r.Status == DoctorLeaveRequestStatus.Pending), 1, 2);
        Assert.InRange(await db.Medicines.WithUsableStock(db, today).CountAsync(s => s.Medicine.IsActive && s.Quantity <= s.Medicine.ReorderLevel), 2, 3);

        var locked = await db.Patients.SingleAsync(p => p.Email == "patient.07@cliniccare.local");
        var until = await NoShowRestrictionRule.GetBlockedUntilAsync(db, clock, new ExpiryRulesOptions(), locked.Id);
        Assert.Equal(new DateOnly(2026, 12, 24), until.HasValue ? DateOnly.FromDateTime(until.Value) : default);
        var main = await db.Patients.SingleAsync(p => p.Email == "patient@cliniccare.local");
        Assert.Null(await NoShowRestrictionRule.GetBlockedUntilAsync(db, clock, new ExpiryRulesOptions(), main.Id));
        Assert.True(await db.Appointments.AnyAsync(a => a.PatientId == main.Id && a.Status == AppointmentStatus.Confirmed && a.AppointmentDate > today));

        var unread = await db.Notifications.Where(n => !n.IsRead).GroupBy(n => n.UserId).Select(g => g.Count()).ToListAsync();
        Assert.All(unread, count => Assert.InRange(count, 1, 10));
    }

    private static ServiceProvider Services(string connection, string environment, bool enabled)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { [SurveyDatasetSeed.ConfigurationKey] = enabled.ToString() }).Build());
        services.AddSingleton<IHostEnvironment>(new TestEnvironment(environment));
        services.AddSingleton<IDateTimeProvider>(new FixedClock(NowUtc));
        services.AddDbContext<AppDbContext>(options => options.UseSqlServer(connection));
        services.AddIdentityCore<ApplicationUser>().AddRoles<IdentityRole<Guid>>().AddEntityFrameworkStores<AppDbContext>();
        services.AddScoped<IMrnGenerator, MrnGenerator>();
        return services.BuildServiceProvider();
    }

    private sealed class TestEnvironment(string name) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;
        public string ApplicationName { get; set; } = "ClinicManagement.Api";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private sealed class FixedClock(DateTime utc) : IDateTimeProvider
    {
        private readonly DateTimeProvider converter = new();
        public DateTime UtcNow => utc;
        public DateTime VietnamNow => ConvertUtcToVietnam(utc);
        public DateOnly VietnamToday => DateOnly.FromDateTime(VietnamNow);
        public TimeOnly VietnamTime => TimeOnly.FromDateTime(VietnamNow);
        public TimeZoneInfo VietnamTimeZone => converter.VietnamTimeZone;
        public DateTime ConvertUtcToVietnam(DateTime value) => converter.ConvertUtcToVietnam(value);
        public DateTime ConvertVietnamToUtc(DateTime value) => converter.ConvertVietnamToUtc(value);
    }
}
