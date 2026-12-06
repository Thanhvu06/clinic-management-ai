using ClinicManagement.Application.Common.Interfaces;
using ClinicManagement.Domain.Entities;
using ClinicManagement.Infrastructure.Schedules;
using Microsoft.EntityFrameworkCore;

namespace ClinicManagement.Infrastructure.Persistence;

internal static class DevelopmentDemoTopUpSlots
{
    internal static async Task EnsureAsync(AppDbContext db, long[] doctorIds, DateOnly today, DateOnly lastDay, CancellationToken ct,
        IClinicOperatingHoursPolicy? operatingHours = null,
        Func<long, DateOnly, IReadOnlyList<(TimeOnly Start, TimeOnly End)>>? fallbackShifts = null)
    {
        var hours = operatingHours ?? db.OperatingHours;
        var schedules = (await db.DoctorWorkSchedules.Where(x => doctorIds.Contains(x.DoctorId) && x.WorkDate >= today && x.WorkDate <= lastDay)
            .ToListAsync(ct)).ToLookup(x => (x.DoctorId, x.WorkDate));
        var slots = await db.AppointmentSlots.Where(x => doctorIds.Contains(x.DoctorId) && x.SlotDate >= today && x.SlotDate <= lastDay).ToListAsync(ct);
        var keys = slots.Select(x => (x.DoctorId, x.SlotDate, x.StartTime)).ToHashSet();
        foreach (var doctorId in doctorIds)
        for (var date = today; date <= lastDay; date = date.AddDays(1))
        {
            if (!hours.IsOpen(date)) continue;
            var day = schedules[(doctorId, date)];
            var shifts = SlotWorkingHours.ExplicitShifts(hours, day);
            if (shifts is null)
            {
                shifts = (fallbackShifts?.Invoke(doctorId, date) ?? hours.GetSeedShifts(date)).ToArray();
                foreach (var (start, end) in shifts)
                {
                    if (day.Any(s => s.StartTime == start && s.EndTime == end)) continue;
                    db.DoctorWorkSchedules.Add(new DoctorWorkSchedule
                    {
                        DoctorId = doctorId, WorkDate = date, StartTime = start, EndTime = end
                    });
                }
            }
            foreach (var (start, end) in shifts)
            for (var minute = start.ToTimeSpan(); minute + TimeSpan.FromMinutes(30) <= end.ToTimeSpan(); minute += TimeSpan.FromMinutes(30))
            {
                var time = TimeOnly.FromTimeSpan(minute);
                if (!keys.Add((doctorId, date, time))) continue;
                db.AppointmentSlots.Add(new AppointmentSlot { DoctorId = doctorId, SlotDate = date, StartTime = time, EndTime = time.AddMinutes(30) });
            }
        }
        await db.SaveChangesAsync(ct);
    }
}
