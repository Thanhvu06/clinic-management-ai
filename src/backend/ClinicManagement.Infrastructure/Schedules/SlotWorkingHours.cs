using ClinicManagement.Application.Common.Interfaces;
using ClinicManagement.Domain.Entities;

namespace ClinicManagement.Infrastructure.Schedules;

internal static class SlotWorkingHours
{
    internal static (TimeOnly Start, TimeOnly End)[]? ExplicitShifts(
        IClinicOperatingHoursPolicy operatingHours, IEnumerable<DoctorWorkSchedule> schedules)
    {
        var roster = schedules.ToArray();
        var legacyTemplate = ClinicOperatingHoursPolicy.TwentyFourSevenShifts;
        // Old development data has no seed marker. Only the complete three-shift template identifies a legacy day.
        if (!operatingHours.IsTwentyFourSeven &&
            legacyTemplate.All(window => roster.Any(s => s.IsActive && (s.StartTime, s.EndTime) == window)))
            roster = roster.Where(s => !legacyTemplate.Contains((s.StartTime, s.EndTime))).ToArray();

        return roster.Length == 0 ? null :
            roster.Where(s => s.IsActive).Select(s => (s.StartTime, s.EndTime)).Distinct().ToArray();
    }

    internal static bool Includes(IReadOnlyList<(TimeOnly Start, TimeOnly End)> windows, TimeOnly start, TimeOnly end) =>
        windows.Any(w => w.Start <= start && w.End >= end);
}
