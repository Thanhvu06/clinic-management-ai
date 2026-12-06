using ClinicManagement.Application.Common.Constants;
using ClinicManagement.Application.Common.Interfaces;
using ClinicManagement.Application.Mpi.Interfaces;
using ClinicManagement.Infrastructure.Appointments;
using ClinicManagement.Infrastructure.Identity;
using ClinicManagement.Infrastructure.Mpi;
using ClinicManagement.Infrastructure.Persistence;
using ClinicManagement.Infrastructure.Persistence.Survey;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ClinicManagement.IntegrationTests;

public sealed class SurveySlotCoverageSeedTests
{
    [Fact]
    public async Task Survey_top_up_keeps_bookings_and_adds_one_ent_doctor_with_eight_weeks_of_slots()
    {
        var database = $"ClinicSurveyCoverage_{Guid.NewGuid():N}";
        var connection = SqlServerTestHelper.GetTestDatabaseConnectionString(database);
        IDateTimeProvider clock = new DemoPolishRound4SeedTests.FixedClock(new DateTime(2026, 12, 6, 3, 0, 0, DateTimeKind.Utc));
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { EnvironmentName = Environments.Development });
        builder.Logging.ClearProviders();
        builder.Configuration[SurveyDatasetSeed.ConfigurationKey] = "true";
        builder.Services.AddSingleton(clock);
        builder.Services.AddDbContext<AppDbContext>(options => options.UseSqlServer(connection));
        builder.Services.AddIdentityCore<ApplicationUser>().AddRoles<IdentityRole<Guid>>().AddEntityFrameworkStores<AppDbContext>();
        builder.Services.AddScoped<IMrnGenerator, MrnGenerator>();
        using var host = builder.Build();

        try
        {
            await using var scope = host.Services.CreateAsyncScope();
            var services = scope.ServiceProvider;
            await SurveyDatasetSeed.SeedFreshDatabaseAsync(services);
            var db = services.GetRequiredService<AppDbContext>();
            var doctorCount = await db.Doctors.CountAsync();
            var appointmentCount = await db.Appointments.CountAsync();
            var bookedSlots = await db.AppointmentSlots.CountAsync(s => s.IsBooked);

            await SurveySlotCoverageSeed.EnsureAsync(services, clock);

            var doctor = await (from candidate in db.Doctors
                                join user in db.Users on candidate.UserId equals user.Id
                                where user.Email == SurveySlotCoverageSeed.SecondEntEmail
                                select candidate).SingleAsync();
            var ent = await db.DoctorSpecialties.SingleAsync(s => s.DoctorId == doctor.Id && s.Specialty.SpecialtyCode == "SP05");
            Assert.True(ent.IsPrimary);
            Assert.NotEmpty(await AppointmentFacilityResolver.GetEligibleAsync(db, doctor.Id, ent.SpecialtyId));
            Assert.Equal(doctorCount + 1, await db.Doctors.CountAsync());
            var users = services.GetRequiredService<UserManager<ApplicationUser>>();
            var account = await users.FindByEmailAsync(SurveySlotCoverageSeed.SecondEntEmail);
            Assert.NotNull(account);
            Assert.True(await users.IsInRoleAsync(account, RoleNames.Doctor));
            Assert.True(await users.CheckPasswordAsync(account, "Demo@12345"));

            var sourceId = await db.Doctors.Where(d => db.Users.Any(u => u.Email == "bacsi.04@cliniccare.local" && u.Id == d.UserId))
                .Select(d => d.Id).SingleAsync();
            var leaveDay = new DateOnly(2026, 12, 14);
            var sourceSlots = await db.AppointmentSlots.Where(s => s.DoctorId == sourceId && s.SlotDate == leaveDay)
                .OrderBy(s => s.StartTime).Select(s => new { s.StartTime, s.EndTime }).ToListAsync();
            Assert.NotEmpty(sourceSlots);
            Assert.Equal(sourceSlots, await db.AppointmentSlots.Where(s => s.DoctorId == doctor.Id && s.SlotDate == leaveDay && !s.IsBooked)
                .OrderBy(s => s.StartTime).Select(s => new { s.StartTime, s.EndTime }).ToListAsync());
            var expectedHorizon = clock.VietnamToday.AddDays(56);
            Assert.True(await db.AppointmentSlots.AsNoTracking().Where(s => s.DoctorId == doctor.Id).MaxAsync(s => s.SlotDate) >= expectedHorizon);
            var counts = (await db.Users.CountAsync(), await db.Doctors.CountAsync(), await db.DoctorWorkSchedules.CountAsync(),
                await db.AppointmentSlots.CountAsync(), await db.StaffFacilityAssignments.CountAsync());

            await using var repeat = host.Services.CreateAsyncScope();
            await SurveySlotCoverageSeed.EnsureAsync(repeat.ServiceProvider, clock);

            Assert.Equal(counts, (await db.Users.CountAsync(), await db.Doctors.CountAsync(), await db.DoctorWorkSchedules.CountAsync(),
                await db.AppointmentSlots.CountAsync(), await db.StaffFacilityAssignments.CountAsync()));
            Assert.Equal(appointmentCount, await db.Appointments.CountAsync());
            Assert.Equal(bookedSlots, await db.AppointmentSlots.CountAsync(s => s.IsBooked));
        }
        finally
        {
            await SqlServerTestHelper.DropDatabaseAsync(database);
        }
    }
}
