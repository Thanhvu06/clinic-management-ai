using ClinicManagement.Application.Common.Interfaces;
using ClinicManagement.Domain.Constants;

namespace ClinicManagement.Infrastructure.Schedules;

// The footer and both assistants must show the same hours, lunch break included, so the default
// location text is always expanded from the operating-hours policy.
public static class ClinicOpeningHoursText
{
    public static string For(string? stored, IClinicOperatingHoursPolicy policy)
    {
        if (string.IsNullOrWhiteSpace(stored)) return Shifts(policy);
        return stored is ClinicOperatingHoursText.Standard or ClinicOperatingHoursText.TwentyFourSeven ? Shifts(policy) : stored;
    }

    public static string Shifts(IClinicOperatingHoursPolicy policy)
    {
        if (policy.IsTwentyFourSeven) return policy.DisplayText;
        var monday = new DateOnly(2026, 1, 5);
        string Hours(DateOnly day) => string.Join(", ", policy.GetSeedShifts(day).Select(window => $"{window.Start:HH\\:mm}–{window.End:HH\\:mm}"));
        return $"Thứ 2 – Thứ 6: {Hours(monday)} · Thứ 7: {Hours(monday.AddDays(5))} · Chủ nhật nghỉ";
    }
}
