using ClinicManagement.Application.Appointments.Interfaces;
using ClinicManagement.Application.Authentication.Interfaces;
using ClinicManagement.Application.Common.Exceptions;
using ClinicManagement.Domain.Entities;
using ClinicManagement.Infrastructure.Persistence;
using ClinicManagement.Infrastructure.Schedules;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ClinicManagement.IntegrationTests;

public sealed class SlotWorkingHoursTests
{
    [Fact]
    public async Task Coverage_respects_existing_roster_and_does_not_generate_slots_outside_it()
    {
        using var factory = new FixedSeedWebApplicationFactory();
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        await DevelopmentDataSeeder.SeedMasterDataAsync(services);
        var db = services.GetRequiredService<AppDbContext>();
        var doctorId = await db.Doctors.Select(d => d.Id).FirstAsync();
        var day = new DateOnly(2026, 11, 30);
        db.DoctorWorkSchedules.Add(new DoctorWorkSchedule
        {
            DoctorId = doctorId, WorkDate = day, StartTime = new TimeOnly(10, 15), EndTime = new TimeOnly(11, 25)
        });
        var dayOff = day.AddDays(2);
        db.DoctorWorkSchedules.Add(new DoctorWorkSchedule
        {
            DoctorId = doctorId, WorkDate = dayOff, StartTime = new TimeOnly(8, 0), EndTime = new TimeOnly(17, 0), IsActive = false
        });
        await db.SaveChangesAsync();

        await DevelopmentDemoTopUpSlots.EnsureAsync(db, [doctorId], day, dayOff, CancellationToken.None);
        var slots = await db.AppointmentSlots.Where(s => s.DoctorId == doctorId && s.SlotDate == day).ToListAsync();
        Assert.Equal(2, slots.Count);
        Assert.All(slots, s =>
        {
            Assert.True(s.StartTime >= new TimeOnly(10, 15));
            Assert.True(s.EndTime <= new TimeOnly(11, 25));
        });
        var fallback = await db.AppointmentSlots.Where(s => s.DoctorId == doctorId && s.SlotDate == day.AddDays(1)).ToListAsync();
        Assert.NotEmpty(fallback);
        Assert.All(fallback, s => Assert.Contains(ClinicOperatingHoursPolicy.Standard.GetSeedShifts(s.SlotDate),
            shift => s.StartTime >= shift.Start && s.EndTime <= shift.End));
        Assert.False(await db.AppointmentSlots.AnyAsync(s => s.DoctorId == doctorId && s.SlotDate == dayOff));
    }

    [Fact]
    public async Task Patient_booking_rejects_legacy_overnight_slot_even_though_it_exists()
    {
        using var parent = new FixedSeedWebApplicationFactory(new DateTime(2026, 11, 26, 2, 0, 0, DateTimeKind.Utc));
        var user = new OperatingHoursTestUser();
        using var factory = parent.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.Configure<ClinicOperatingHoursOptions>(options => options.Mode = "Standard");
            services.AddSingleton<ICurrentUserService>(user);
        }));
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        await DevelopmentDataSeeder.SeedMasterDataAsync(services);
        var db = services.GetRequiredService<AppDbContext>();
        var doctorUser = await db.Users.SingleAsync(u => u.Email == "doctor@cliniccare.local");
        var doctor = await db.Doctors.Include(d => d.DoctorSpecialties).SingleAsync(d => d.UserId == doctorUser.Id);
        user.UserId = await db.Patients.Where(p => p.Email == "patient@cliniccare.local").Select(p => p.UserId).SingleAsync();
        var facilityId = await db.Facilities.Where(f => f.Code == "CS01").Select(f => f.Id).SingleAsync();
        var specialtyId = doctor.DoctorSpecialties.Single(s => s.IsPrimary).SpecialtyId;
        var day = new DateOnly(2026, 11, 30);
        var night = new AppointmentSlot { DoctorId = doctor.Id, SlotDate = day, StartTime = new(0, 0), EndTime = new(0, 30) };
        var daytime = new AppointmentSlot { DoctorId = doctor.Id, SlotDate = day, StartTime = new(8, 0), EndTime = new(8, 30) };
        foreach (var (start, end) in ClinicOperatingHoursPolicy.TwentyFourSevenShifts)
            db.DoctorWorkSchedules.Add(new DoctorWorkSchedule { DoctorId = doctor.Id, WorkDate = day, StartTime = start, EndTime = end });
        db.AppointmentSlots.AddRange(night, daytime);
        await db.SaveChangesAsync();

        var availability = services.GetRequiredService<IAppointmentAvailabilityPolicy>();
        var slots = await availability.GetAvailableSlotsAsync(new BatchSlotAvailabilityRequest
        {
            DoctorId = doctor.Id, FromDate = day, ToDate = day
        });
        Assert.DoesNotContain(slots, slot => slot.SlotId == night.Id);
        Assert.Contains(slots, slot => slot.SlotId == daytime.Id);
        var booking = services.GetRequiredService<IAppointmentService>();
        var error = await Assert.ThrowsAsync<BusinessException>(() => booking.CreateAppointmentAsync(new()
        {
            DoctorId = doctor.Id, SpecialtyId = specialtyId, FacilityId = facilityId, AppointmentSlotId = night.Id,
            Reason = "Kiểm tra giới hạn giờ làm việc"
        }));
        Assert.Equal("SLOT_OUTSIDE_WORKING_HOURS", error.ErrorCode);
        Assert.False((await db.AppointmentSlots.AsNoTracking().SingleAsync(s => s.Id == night.Id)).IsBooked);
    }
}
