using System.Data;
using ClinicManagement.Application.Common.Constants;
using ClinicManagement.Application.Common.Interfaces;
using ClinicManagement.Domain.Entities;
using ClinicManagement.Infrastructure.Identity;
using ClinicManagement.Infrastructure.Schedules;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace ClinicManagement.Infrastructure.Persistence.Survey;

public static class SurveySlotCoverageSeed
{
    public const int CoverageWeeks = 8;
    public const string SecondEntEmail = "bacsi.11@cliniccare.local";

    private const string EntRosterEmail = "bacsi.04@cliniccare.local";
    private const string EntSpecialtyCode = "SP05";

    public static async Task EnsureAsync(IServiceProvider services, IDateTimeProvider clock, CancellationToken ct = default)
    {
        SurveyDatasetSeed.EnsureAllowed(services.GetRequiredService<IHostEnvironment>(), services.GetRequiredService<IConfiguration>());
        var db = services.GetRequiredService<AppDbContext>();
        if (db.OperatingHours.IsTwentyFourSeven)
            throw new InvalidOperationException("Dữ liệu khảo sát dùng giờ làm việc chuẩn.");

        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        // The marker is immutable and excludes empty or non-survey databases from the top-up.
        if (!await db.SystemAuditLogs.AnyAsync(l => l.Action == SurveyDatasetSeed.MarkerAction, ct))
            throw new InvalidOperationException("Không tìm thấy dữ liệu khảo sát đã khởi tạo.");

        var lockResource = "ClinicManagement.SurveySlotCoverage";
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            DECLARE @result int;
            EXEC @result = sys.sp_getapplock @Resource = {lockResource}, @LockMode = 'Exclusive',
                @LockOwner = 'Transaction', @LockTimeout = 15000;
            IF @result < 0 THROW 50000, 'Could not lock survey slot coverage.', 1;
            """, ct);

        var roster = await (from doctor in db.Doctors.AsNoTracking()
                            join user in db.Users.AsNoTracking() on doctor.UserId equals user.Id
                            where doctor.IsActive && user.IsActive && user.Email != null &&
                                  user.Email.EndsWith("@cliniccare.local") && user.Email != SecondEntEmail
                            orderby user.Email != "doctor@cliniccare.local", user.Email
                            select new { doctor.Id, doctor.UserId, user.Email }).ToListAsync(ct);
        var rosterIndices = roster.Select((doctor, index) => (doctor.Id, index))
            .ToDictionary(doctor => doctor.Id, doctor => doctor.index);
        var ent = roster.Single(doctor => doctor.Email == EntRosterEmail);
        var substituteId = await EnsureSecondEntDoctorAsync(db, services.GetRequiredService<UserManager<ApplicationUser>>(),
            ent.UserId, clock, ct);

        var hours = ClinicOperatingHoursPolicy.Standard;
        var today = clock.VietnamToday;
        var lastDay = today.AddDays(CoverageWeeks * 7);
        while (!hours.IsOpen(lastDay)) lastDay = lastDay.AddDays(1);

        await DevelopmentDemoTopUpSlots.EnsureAsync(db, rosterIndices.Keys.ToArray(), today, lastDay, ct, hours,
            (doctorId, date) => SurveyDatasetSeed.RosterShifts(rosterIndices[doctorId], date));

        var entShifts = (await db.DoctorWorkSchedules.AsNoTracking()
            .Where(s => s.DoctorId == ent.Id && s.WorkDate >= today && s.WorkDate <= lastDay)
            .ToListAsync(ct)).ToLookup(s => s.WorkDate);
        await DevelopmentDemoTopUpSlots.EnsureAsync(db, [substituteId], today, lastDay, ct, hours,
            (_, date) => SlotWorkingHours.ExplicitShifts(hours, entShifts[date])
                ?? SurveyDatasetSeed.RosterShifts(rosterIndices[ent.Id], date));

        await transaction.CommitAsync(ct);
    }

    private static async Task<long> EnsureSecondEntDoctorAsync(AppDbContext db, UserManager<ApplicationUser> users,
        Guid rosterUserId, IDateTimeProvider clock, CancellationToken ct)
    {
        var user = await users.FindByEmailAsync(SecondEntEmail);
        if (user is null)
        {
            user = new ApplicationUser
            {
                UserName = SecondEntEmail,
                Email = SecondEntEmail,
                EmailConfirmed = true,
                PhoneNumber = "0982000011",
                FullName = "Nguyễn Thị Minh Anh",
                IsActive = true,
                CreatedAt = clock.UtcNow,
                UpdatedAt = clock.UtcNow
            };
            EnsureIdentitySucceeded(await users.CreateAsync(user, "Demo@12345"));
        }
        if (!await users.IsInRoleAsync(user, RoleNames.Doctor))
            EnsureIdentitySucceeded(await users.AddToRoleAsync(user, RoleNames.Doctor));

        var specialtyId = await db.Specialties.Where(s => s.SpecialtyCode == EntSpecialtyCode)
            .Select(s => s.Id).SingleAsync(ct);
        var doctor = await db.Doctors.Include(d => d.DoctorSpecialties).SingleOrDefaultAsync(d => d.UserId == user.Id, ct);
        if (doctor is null)
        {
            doctor = new Doctor { UserId = user.Id, AcademicTitle = "BS.CKI", ExperienceYears = 8, IsActive = true };
            db.Doctors.Add(doctor);
        }
        if (!doctor.DoctorSpecialties.Any(s => s.SpecialtyId == specialtyId))
            doctor.DoctorSpecialties.Add(new DoctorSpecialty { SpecialtyId = specialtyId, IsPrimary = true });

        var assignments = await (from source in db.StaffFacilityAssignments
                                 join department in db.Departments on source.FacilityId equals department.FacilityId
                                 where source.UserId == rosterUserId && source.IsActive && source.Role == RoleNames.Doctor &&
                                       department.IsActive && department.SpecialtyId == specialtyId &&
                                       (source.DepartmentId == null || source.DepartmentId == department.Id) &&
                                       !db.StaffFacilityAssignments.Any(a => a.UserId == user.Id &&
                                           a.FacilityId == source.FacilityId && a.Role == RoleNames.Doctor)
                                 orderby department.Id
                                 select new { source.FacilityId, DepartmentId = department.Id, source.IsPrimary }).ToListAsync(ct);
        foreach (var assignment in assignments.DistinctBy(a => a.FacilityId))
        {
            db.StaffFacilityAssignments.Add(new StaffFacilityAssignment
            {
                UserId = user.Id,
                FacilityId = assignment.FacilityId,
                DepartmentId = assignment.DepartmentId,
                Role = RoleNames.Doctor,
                IsPrimary = assignment.IsPrimary,
                AssignedAtUtc = clock.UtcNow
            });
        }
        await db.SaveChangesAsync(ct);
        return doctor.Id;
    }

    private static void EnsureIdentitySucceeded(IdentityResult result)
    {
        if (!result.Succeeded)
            throw new InvalidOperationException(string.Join("; ", result.Errors.Select(e => e.Description)));
    }
}
