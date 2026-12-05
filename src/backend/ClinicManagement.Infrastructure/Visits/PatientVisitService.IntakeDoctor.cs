using ClinicManagement.Application.Common.Constants;
using ClinicManagement.Application.Common.Exceptions;
using ClinicManagement.Domain.Entities;
using ClinicManagement.Domain.Enums;
using ClinicManagement.Infrastructure.Schedules;
using Microsoft.EntityFrameworkCore;

namespace ClinicManagement.Infrastructure.Visits;

public partial class PatientVisitService
{
    private async Task<Doctor> ResolveIntakeDoctorAsync(long? doctorId, Department department, CancellationToken cancellationToken)
    {
        if (doctorId.HasValue)
        {
            var doctor = await _dbContext.Doctors.FirstOrDefaultAsync(d => d.Id == doctorId.Value && d.IsActive, cancellationToken)
                ?? throw new NotFoundException("Bác sĩ được chỉ định không tồn tại hoặc không hoạt động.");
            await ValidateDoctorFacilityAssignmentAsync(doctor, department.FacilityId, cancellationToken);
            await EnsureDoctorNotOnApprovedLeaveAsync(doctor.Id, cancellationToken);
            if (string.IsNullOrWhiteSpace(await GetDoctorNameAsync(doctor.Id, cancellationToken)))
                throw new BusinessException("INTAKE_DOCTOR_REQUIRED", "Bác sĩ đã chọn chưa có họ tên. Vui lòng chọn bác sĩ phụ trách khác.");
            return doctor;
        }

        var now = _dateTimeProvider.VietnamNow;
        var date = DateOnly.FromDateTime(now);
        var time = TimeOnly.FromDateTime(now);
        var hours = _dbContext.OperatingHours;
        if (!hours.IsTwentyFourSeven && !CoversTime(hours.GetSeedShifts(date), time))
            throw new BusinessException("INTAKE_DOCTOR_REQUIRED",
                "Hiện ngoài giờ làm việc của cơ sở. Vui lòng chọn bác sĩ phụ trách cụ thể để tiếp nhận.");

        var candidates = await (from doctor in _dbContext.Doctors.AsNoTracking()
            join user in _dbContext.Users.AsNoTracking() on doctor.UserId equals user.Id
            where doctor.IsActive && user.IsActive && user.FullName.Trim() != "" &&
                (department.SpecialtyId == null || doctor.DoctorSpecialties.Any(s => s.SpecialtyId == department.SpecialtyId)) &&
                _dbContext.StaffFacilityAssignments.Any(a => a.UserId == doctor.UserId && a.FacilityId == department.FacilityId
                    && a.IsActive && a.Role == RoleNames.Doctor) &&
                !doctor.LeaveRequests.Any(leave => leave.Status == DoctorLeaveRequestStatus.Approved
                    && leave.StartDateTime <= now && leave.EndDateTime > now)
            orderby doctor.Id
            select new { Doctor = doctor, Shifts = doctor.WorkSchedules.Where(s => s.WorkDate == date).ToList() })
            .ToListAsync(cancellationToken);

        return candidates.FirstOrDefault(candidate =>
                SlotWorkingHours.ExplicitShifts(hours, candidate.Shifts) is { } shifts && CoversTime(shifts, time))
            ?.Doctor ?? throw new BusinessException("INTAKE_DOCTOR_REQUIRED",
                "Hiện không có bác sĩ trực cho khoa đã chọn. Vui lòng chọn bác sĩ phụ trách cụ thể để tiếp nhận.");
    }

    private static bool CoversTime(IReadOnlyList<(TimeOnly Start, TimeOnly End)> shifts, TimeOnly time) =>
        shifts.Any(shift => shift.Start <= time && time < shift.End);
}
