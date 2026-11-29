using ClinicManagement.Application.Appointments.DTOs.Doctor;
using ClinicManagement.Application.Common.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace ClinicManagement.Infrastructure.Appointments;

public partial class DoctorAppointmentService
{
    public async Task<List<DoctorScheduleDayDto>> GetDoctorScheduleAsync(DateOnly fromDate, DateOnly toDate)
    {
        if (toDate < fromDate)
            throw new BusinessException("INVALID_DATE_RANGE", "Ngày kết thúc phải bằng hoặc sau ngày bắt đầu.");

        if (toDate.DayNumber - fromDate.DayNumber > 365)
            throw new BusinessException("DATE_RANGE_TOO_LARGE", "Khoảng xem lịch không được vượt quá 366 ngày.");

        var doctor = await GetCurrentDoctorAsync();

        var schedules = await _dbContext.DoctorWorkSchedules
            .AsNoTracking()
            .Where(ws => ws.DoctorId == doctor.Id && ws.WorkDate >= fromDate && ws.WorkDate <= toDate)
            .OrderBy(ws => ws.WorkDate).ThenBy(ws => ws.StartTime)
            .ToListAsync();

        var slots = await _dbContext.AppointmentSlots
            .AsNoTracking()
            .Where(s => s.DoctorId == doctor.Id && s.SlotDate >= fromDate && s.SlotDate <= toDate)
            .OrderBy(s => s.SlotDate).ThenBy(s => s.StartTime)
            .ToListAsync();

        var appointments = await (from a in _dbContext.Appointments
                                  join p in _dbContext.Patients on a.PatientId equals p.Id
                                  join u in _dbContext.Users on p.UserId equals (Guid?)u.Id into uGroup
                                  from u in uGroup.DefaultIfEmpty()
                                  where a.DoctorId == doctor.Id && a.AppointmentDate >= fromDate && a.AppointmentDate <= toDate
                                  select new DoctorScheduleAppointmentRow(
                                      a.Id,
                                      a.AppointmentSlotId,
                                      a.ShortCode ?? a.AppointmentCode,
                                      a.Status,
                                      u != null ? u.FullName : (p.FullName ?? string.Empty))).ToListAsync();

        var apptMap = DoctorScheduleSlotStates.OccupyingAppointments(appointments);
        var vietnamNow = _dateTimeProvider.VietnamNow;
        var schedulesByDay = schedules.ToLookup(schedule => schedule.WorkDate);
        var slotsByDay = slots.ToLookup(slot => slot.SlotDate);

        var groupedDays = new List<DoctorScheduleDayDto>();
        for (var d = fromDate; d <= toDate; d = d.AddDays(1))
        {
            var date = d;
            var daySchedules = schedulesByDay[date].ToArray();
            var ownedSlots = DoctorScheduleSlotStates.BySchedule(_dbContext.OperatingHours, daySchedules, slotsByDay[date]);

            var shiftDtos = new List<DoctorShiftDto>();
            foreach (var sch in daySchedules)
            {
                var schSlots = ownedSlots[sch.Id]
                    .Select(s => DoctorScheduleSlotStates.Build(s, apptMap.GetValueOrDefault(s.Id), vietnamNow))
                    .ToList();
                if (schSlots.Count == 0 && date.ToDateTime(sch.EndTime) > vietnamNow) continue;

                var shiftName = DoctorDashboardShifts.ShiftName(sch, _dbContext.OperatingHours.IsTwentyFourSeven);
                var bookedCount = schSlots.Count(s => s.IsBooked);

                shiftDtos.Add(new DoctorShiftDto
                {
                    ScheduleId = sch.Id,
                    ShiftName = shiftName,
                    StartTime = sch.StartTime,
                    EndTime = sch.EndTime,
                    IsActive = sch.IsActive,
                    TotalSlots = schSlots.Count,
                    BookedSlots = bookedCount,
                    AvailableSlots = schSlots.Count - bookedCount,
                    Slots = schSlots
                });
            }

            var dayName = date.DayOfWeek switch
            {
                DayOfWeek.Monday => "Thứ Hai",
                DayOfWeek.Tuesday => "Thứ Ba",
                DayOfWeek.Wednesday => "Thứ Tư",
                DayOfWeek.Thursday => "Thứ Năm",
                DayOfWeek.Friday => "Thứ Sáu",
                DayOfWeek.Saturday => "Thứ Bảy",
                DayOfWeek.Sunday => "Chủ Nhật",
                _ => string.Empty
            };

            groupedDays.Add(new DoctorScheduleDayDto
            {
                Date = date,
                DayOfWeekName = dayName,
                Shifts = shiftDtos
            });
        }

        return groupedDays;
    }
}
