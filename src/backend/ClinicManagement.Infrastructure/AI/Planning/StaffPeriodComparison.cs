using System.Globalization;

namespace ClinicManagement.Infrastructure.AI.Planning;

/// <summary>
/// Two periods to compare. When the current week, month or quarter has not ended yet,
/// both sides are cut to the days elapsed so far (01–03/12 against 01–03/11) and the
/// whole previous period is kept only as a reference.
/// </summary>
internal sealed record StaffPeriodComparison(
    StaffCopilotPeriod Current, StaffCopilotPeriod Previous, StaffCopilotPeriod FullPrevious, string? Unit)
{
    public bool IsPartial => Unit is not null;

    public string CurrentLabel => Unit is null ? Current.Label : $"{Unit} tính đến {Current.To.ToString("dd/MM", CultureInfo.InvariantCulture)}";

    public string PreviousLabel => IsPartial
        ? $"Cùng số ngày kỳ trước ({Short(Previous.From)} – {Full(Previous.To)})"
        : Previous.Label;

    public string FullPreviousLabel => $"Cả kỳ trước ({Full(FullPrevious.From)} – {Full(FullPrevious.To)})";

    public static StaffPeriodComparison Build(StaffCopilotPeriod current, StaffCopilotPeriod previous, DateOnly today, string? currentPhrase = null)
    {
        var unit = ResolveUnit(current, currentPhrase);
        if (unit is null || today < current.From || today >= NaturalEnd(current.From, unit.Value))
            return new(current, previous, previous, null);
        var elapsed = today.DayNumber - current.From.DayNumber + 1;
        var previousEnd = previous.From.AddDays(elapsed - 1);
        var fullPrevious = IsUnitStart(previous.From, unit.Value) ? new StaffCopilotPeriod(previous.From, NaturalEnd(previous.From, unit.Value)) : previous;
        return new(new StaffCopilotPeriod(current.From, today), new StaffCopilotPeriod(previous.From, previousEnd < previous.To ? previousEnd : previous.To),
            fullPrevious, unit.Value switch { PeriodUnit.Week => "Tuần này", PeriodUnit.Month => "Tháng này", _ => "Quý này" });
    }

    /// <summary>"Kỳ trước chỉ có dữ liệu từ dd/MM/yyyy" when the earliest data in the system falls inside or after the previous period.</summary>
    public static string? DataStartNote(DateOnly? earliest, StaffCopilotPeriod previous) =>
        earliest is not { } start || start <= previous.From ? null
            : start > previous.To ? $"Kỳ trước chưa có dữ liệu (dữ liệu trong hệ thống bắt đầu từ {Full(start)})"
            : $"Kỳ trước chỉ có dữ liệu từ {Full(start)}";

    /// <summary>Null when the previous period has data; otherwise the sentence that replaces the 0 baseline and its percentage.</summary>
    public static string? NoPreviousDataNote(DateOnly? earliest, DateOnly comparedUntil, StaffCopilotPeriod current,
        StaffCopilotPeriod previous, string? currentPhrase = null)
    {
        if (earliest is { } start && start <= comparedUntil) return null;
        var name = previous.To.AddDays(1) != current.From ? "Kỳ so sánh" : ResolveUnit(current, currentPhrase) switch
        {
            PeriodUnit.Week => "Tuần trước",
            PeriodUnit.Month => "Tháng trước",
            PeriodUnit.Quarter => "Quý trước",
            _ => "Kỳ trước"
        };
        return $"{name} chưa có dữ liệu để so sánh" + (earliest is { } first ? $" (dữ liệu bắt đầu từ {Full(first)})" : "");
    }

    private static PeriodUnit? ResolveUnit(StaffCopilotPeriod current, string? currentPhrase) => currentPhrase switch
    {
        "quy nay" => PeriodUnit.Quarter,
        "thang nay" => PeriodUnit.Month,
        "tuan nay" => PeriodUnit.Week,
        _ => UnitOf(current)
    };

    private enum PeriodUnit { Week, Month, Quarter }

    private static PeriodUnit? UnitOf(StaffCopilotPeriod period)
    {
        if (period.From == period.To) return null;
        if (period.From.DayOfWeek == DayOfWeek.Monday && period.To.DayNumber - period.From.DayNumber == 6) return PeriodUnit.Week;
        if (period.From.Day != 1 || period.To.Year != period.From.Year || period.To < period.From) return null;
        if (period.To.Month == period.From.Month) return PeriodUnit.Month;
        return (period.From.Month - 1) % 3 == 0 && period.To.Month - period.From.Month <= 2 ? PeriodUnit.Quarter : null;
    }

    private static bool IsUnitStart(DateOnly day, PeriodUnit unit) => unit switch
    {
        PeriodUnit.Week => day.DayOfWeek == DayOfWeek.Monday,
        PeriodUnit.Month => day.Day == 1,
        _ => day.Day == 1 && (day.Month - 1) % 3 == 0
    };

    private static DateOnly NaturalEnd(DateOnly start, PeriodUnit unit) => unit switch
    {
        PeriodUnit.Week => start.AddDays(6),
        PeriodUnit.Month => start.AddMonths(1).AddDays(-1),
        _ => start.AddMonths(3).AddDays(-1)
    };

    private static string Short(DateOnly day) => day.ToString("dd/MM", CultureInfo.InvariantCulture);
    private static string Full(DateOnly day) => day.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
}
