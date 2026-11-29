using ClinicManagement.Application.Common.Interfaces;
using ClinicManagement.Domain.Entities;

namespace ClinicManagement.Infrastructure.Schedules;

internal static class SlotWorkingHours
{
    internal static (TimeOnly Start, TimeOnly End)[]? ExplicitShifts(
        IClinicOperatingHoursPolicy operatingHours, IEnumerable<DoctorWorkSchedule> schedules)
    {
        var roster = schedules.ToArray();
        var legacy = LegacyShifts(operatingHours, roster);
        if (legacy.Count > 0)
            roster = roster.Where(s => !legacy.Contains(s.Id)).ToArray();

        return roster.Length == 0 ? null :
            roster.Where(s => s.IsActive).Select(s => (s.StartTime, s.EndTime)).Distinct().ToArray();
    }

    internal static HashSet<long> LegacyShifts(IClinicOperatingHoursPolicy operatingHours, IReadOnlyList<DoctorWorkSchedule> roster)
    {
        if (operatingHours.IsTwentyFourSeven || roster.Count == 0) return [];
        var template = ClinicOperatingHoursPolicy.TwentyFourSevenShifts;
        var standard = ClinicOperatingHoursPolicy.Standard.GetSeedShifts(roster[0].WorkDate);
        var fillsTemplate = template.All(window => roster.Any(s => (s.StartTime, s.EndTime) == window));
        // A standard shift beside the old template keeps the surviving legacy rows identifiable after cleanup.
        if (standard.Count > 0 && !fillsTemplate && !roster.Any(s => s.IsActive && standard.Contains((s.StartTime, s.EndTime)))) return [];
        return roster.Where(s => template.Contains((s.StartTime, s.EndTime))).Select(s => s.Id).ToHashSet();
    }

    internal static bool Includes(IReadOnlyList<(TimeOnly Start, TimeOnly End)> windows, TimeOnly start, TimeOnly end) =>
        windows.Any(w => w.Start <= start && w.End >= end);
}
