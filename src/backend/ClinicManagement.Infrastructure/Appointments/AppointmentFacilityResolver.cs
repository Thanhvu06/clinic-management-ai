using ClinicManagement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ClinicManagement.Infrastructure.Appointments;

public sealed record EligibleAppointmentFacility(long Id, string Name, bool IsPrimary, string Address);

public static class AppointmentFacilityResolver
{
    public static EligibleAppointmentFacility? DefaultFor(IReadOnlyList<EligibleAppointmentFacility> facilities)
    {
        if (facilities.Count == 1) return facilities[0];
        var primary = facilities.Where(facility => facility.IsPrimary).ToArray();
        return primary.Length == 1 ? primary[0] : null;
    }

    public static async Task<List<EligibleAppointmentFacility>> GetEligibleAsync(AppDbContext db, long doctorId, long specialtyId, CancellationToken ct = default)
    {
        // One Doctor assignment per facility stores the home department, while a doctor can serve secondary specialties there.
        var candidates = await (from doctor in db.Doctors.AsNoTracking()
                                join assignment in db.StaffFacilityAssignments.AsNoTracking() on doctor.UserId equals assignment.UserId
                                join facility in db.Facilities.AsNoTracking() on assignment.FacilityId equals facility.Id
                                join department in db.Departments.AsNoTracking() on assignment.FacilityId equals department.FacilityId
                                where doctor.Id == doctorId && assignment.IsActive && assignment.Role == "Doctor" &&
                                      facility.IsActive && department.IsActive && department.SpecialtyId == specialtyId &&
                                      (!assignment.DepartmentId.HasValue || assignment.DepartmentId == department.Id ||
                                       (db.DoctorSpecialties.Any(s => s.DoctorId == doctorId && s.SpecialtyId == specialtyId && !s.IsPrimary) &&
                                        db.Departments.Any(home => home.Id == assignment.DepartmentId && home.FacilityId == facility.Id && home.IsActive)))
                                select new { facility.Id, facility.Name, facility.Address, assignment.IsPrimary }).ToListAsync(ct);
        return candidates.GroupBy(x => x.Id)
            .Select(group => new EligibleAppointmentFacility(group.Key, group.First().Name, group.Any(x => x.IsPrimary), group.First().Address))
            .OrderBy(x => x.Id).ToList();
    }
}
