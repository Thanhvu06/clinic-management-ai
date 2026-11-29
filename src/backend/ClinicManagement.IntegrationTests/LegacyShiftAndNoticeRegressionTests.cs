using System.Text.Json;
using ClinicManagement.Application.Common.Interfaces;
using ClinicManagement.Domain.Entities;
using ClinicManagement.Domain.Enums;
using ClinicManagement.Infrastructure.Locations;
using ClinicManagement.Infrastructure.Persistence;
using ClinicManagement.Infrastructure.Schedules;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace ClinicManagement.IntegrationTests;

public sealed class LegacyShiftAndNoticeRegressionTests(CustomWebApplicationFactory factory) : IntegrationTestBase(factory)
{
    [Fact]
    public async Task Coverage_worker_generates_only_standard_shifts_with_legacy_configuration()
    {
        using var parent = new FixedSeedWebApplicationFactory(new DateTime(2026, 11, 30, 2, 0, 0, DateTimeKind.Utc));
        using var testing = parent.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.Configure<ClinicOperatingHoursOptions>(options => options.Mode = "TwentyFourSeven")));
        using var scope = testing.Services.CreateScope();
        await DevelopmentDataSeeder.SeedMasterDataAsync(scope.ServiceProvider);
        var clock = scope.ServiceProvider.GetRequiredService<IDateTimeProvider>();
        using var worker = new DevelopmentSlotCoverageWorker(testing.Services.GetRequiredService<IServiceScopeFactory>(),
            clock, NullLogger<DevelopmentSlotCoverageWorker>.Instance);
        await worker.RunOnceAsync(CancellationToken.None);
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var shifts = await db.DoctorWorkSchedules.AsNoTracking().ToListAsync();
        Assert.NotEmpty(shifts);
        Assert.All(shifts, shift => Assert.Contains((shift.StartTime, shift.EndTime),
            ClinicOperatingHoursPolicy.Standard.GetSeedShifts(shift.WorkDate)));
    }

    [Fact]
    public async Task Overlapping_legacy_shifts_do_not_duplicate_slots_or_appear_on_the_future_dashboard()
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var date = GetFutureWorkingDate(79);
        while (date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) date = date.AddDays(1);
        var windows = ClinicOperatingHoursPolicy.Standard.GetSeedShifts(date);
        foreach (var (start, end) in ClinicOperatingHoursPolicy.TwentyFourSevenShifts.Concat(windows))
            db.DoctorWorkSchedules.Add(new DoctorWorkSchedule { DoctorId = DoctorEntityId, WorkDate = date, StartTime = start, EndTime = end });
        foreach (var (start, end) in windows)
        for (var time = start; time < end; time = time.AddMinutes(30))
            db.AppointmentSlots.Add(new AppointmentSlot { DoctorId = DoctorEntityId, SlotDate = date, StartTime = time, EndTime = time.AddMinutes(30) });
        await db.SaveChangesAsync();

        await AuthenticateAsync("doc@test.com");
        var result = await DataAsync($"/api/v1/doctor/schedule?fromDate={date:yyyy-MM-dd}&toDate={date:yyyy-MM-dd}");
        var shifts = Assert.Single(result.EnumerateArray()).GetProperty("shifts").EnumerateArray()
            .Where(shift => shift.GetProperty("totalSlots").GetInt32() > 0).ToArray();
        Assert.Equal(2, shifts.Length);
        Assert.All(shifts, shift => Assert.Equal(7, shift.GetProperty("totalSlots").GetInt32()));
        var slotIds = shifts.SelectMany(s => s.GetProperty("slots").EnumerateArray()).Select(s => s.GetProperty("slotId").GetInt64()).ToArray();
        Assert.Equal(14, slotIds.Distinct().Count());
        var dashboard = await DataAsync($"/api/v1/doctor/dashboard?date={date:yyyy-MM-dd}");
        Assert.Equal(new[] { "08:00:00", "13:30:00" }, dashboard.GetProperty("todayShifts").EnumerateArray()
            .Select(s => s.GetProperty("startTime").GetString()));
    }

    [Fact]
    public async Task Visit_notification_displays_vietnam_time_and_links_to_the_assigned_doctors_visit()
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var facility = await db.Facilities.FirstAsync();
        var department = await db.Departments.FirstAsync(d => d.FacilityId == facility.Id);
        var patient = await db.Patients.SingleAsync(p => p.Id == Patient1EntityId);
        var doctor = await db.Users.SingleAsync(u => u.Id == DoctorId);
        var visit = new PatientVisit
        {
            VisitCode = "VIS-NOTICE-REGRESSION", ShortCode = "LK876512", PatientId = patient.Id,
            FacilityId = facility.Id, DepartmentId = department.Id, AssignedDoctorId = DoctorEntityId,
            CreatedByUserId = ReceptionistId, VisitDate = new DateOnly(2026, 11, 28), QueueNumber = 77,
            CheckedInAtUtc = new DateTime(2026, 11, 28, 2, 15, 0, DateTimeKind.Utc), Status = VisitStatus.NoShow
        };
        db.PatientVisits.Add(visit);
        await db.SaveChangesAsync();
        db.Notifications.Add(new Notification
        {
            UserId = DoctorId, Type = NotificationType.Appointment, Title = "Bỏ về", Message = "Bỏ về: LK876512.",
            Route = "/doctor/queue", RelatedEntityType = "PatientVisit", RelatedEntityId = visit.Id.ToString()
        });
        await db.SaveChangesAsync();

        await AuthenticateAsync("doc@test.com");
        var page = await DataAsync("/api/v1/notifications?group=Appointments");
        var notice = Assert.Single(page.GetProperty("items").EnumerateArray(),
            n => n.GetProperty("relatedEntityId").GetString() == visit.Id.ToString());
        Assert.Equal($"Bỏ về · {patient.FullName} · 28/11 09:15 · {doctor.FullName} · LK876512", notice.GetProperty("message").GetString());
        Assert.Equal($"/doctor/visits/{visit.Id}/examination", notice.GetProperty("route").GetString());
    }

    [Fact]
    public async Task Public_hours_use_the_live_standard_policy_for_a_legacy_24_hour_label()
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var location = new ClinicLocation
        {
            Code = "CS-REGRESSION", Name = "Cơ sở kiểm thử", Address = "Địa chỉ kiểm thử", City = "Test",
            Phone = "0900876543", OpeningHours = ClinicManagement.Domain.Constants.ClinicOperatingHoursText.TwentyFourSeven
        };
        db.ClinicLocations.Add(location);
        await db.SaveChangesAsync();
        var locations = await new LocationService(db).GetActiveLocationsAsync();
        var hours = Assert.Single(locations, row => row.Id == location.Id).OpeningHours;
        Assert.Equal("Thứ 2 – Thứ 6: 08:00–11:30, 13:30–17:00 · Thứ 7: 08:00–11:30 · Chủ nhật nghỉ", hours);
    }

    private async Task<JsonElement> DataAsync(string path)
    {
        var response = await Client.GetAsync(path);
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, body);
        using var json = JsonDocument.Parse(body);
        return json.RootElement.GetProperty("data").Clone();
    }
}
