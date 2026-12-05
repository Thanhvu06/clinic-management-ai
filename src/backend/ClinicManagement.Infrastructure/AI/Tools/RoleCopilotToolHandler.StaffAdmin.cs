using System.Text.RegularExpressions;
using ClinicManagement.Application.AI.Tools;
using ClinicManagement.Domain.Entities;
using ClinicManagement.Domain.Enums;
using ClinicManagement.Infrastructure.AI.Planning;
using Microsoft.EntityFrameworkCore;

namespace ClinicManagement.Infrastructure.AI.Tools;

public sealed partial class RoleCopilotToolHandler
{
    private async Task<AiToolExecutionResult> GetAdminMetricsAsync(AiToolExecutionContext context, CancellationToken ct)
    {
        var today = _clock.VietnamToday;
        var active = _db.PatientVisits.AsNoTracking().Where(v => v.Status != VisitStatus.Cancelled &&
            v.Status != VisitStatus.Completed && v.Status != VisitStatus.NoShow && v.Status != VisitStatus.Transferred);
        var metrics = new
        {
            appointmentsToday = await _db.Appointments.CountAsync(a => a.AppointmentDate == today, ct),
            activeVisits = await active.CountAsync(ct),
            overdueVisits = await active.CountAsync(v => v.VisitDate < today && v.Status == VisitStatus.InConsultation, ct),
            openDiagnosticOrders = await _db.DiagnosticOrders.CountAsync(o => o.Status == DiagnosticOrderStatus.Ordered || o.Status == DiagnosticOrderStatus.InProgress, ct),
            issuedPrescriptions = await _db.Prescriptions.CountAsync(p => p.Status == PrescriptionStatus.Issued || p.Status == PrescriptionStatus.ReservedForPurchase, ct)
        };
        var period = new StaffCopilotPeriod(today, today, true);
        return Completed(metrics, "admin_dashboard_metrics",
            $"{period.Label}\nLượt khám đang mở: {NumberText(metrics.activeVisits)} (gồm {NumberText(metrics.overdueVisits)} lượt quá hạn hoàn tất).");
    }

    private async Task<AiToolExecutionResult> CompareStaffOverviewAsync(StaffCopilotPeriod period, CancellationToken ct)
    {
        var days = period.To.DayNumber - period.From.DayNumber + 1;
        if (period.From.DayNumber < days + 1)
            return StaffTable(period, "Không có khoảng ngày trước đó tương ứng với kỳ đã chọn.", []);
        var requestedPrevious = new StaffCopilotPeriod(period.From.AddDays(-days), period.From.AddDays(-1));
        var comparison = StaffPeriodComparison.Build(period, requestedPrevious, _clock.VietnamToday);
        var previous = comparison.Previous;
        var current = await LoadOverviewAsync(comparison.Current, ct);
        var baseline = await LoadOverviewAsync(previous, ct);
        var earliest = await EarliestCareDateAsync(ct);
        var noData = StaffPeriodComparison.NoPreviousDataNote(earliest, previous.To, period, requestedPrevious);
        var note = noData ?? StaffPeriodComparison.DataStartNote(earliest, previous);
        StaffLookupRow Row(string name, decimal value, decimal before, bool money = false) => noData is null
            ? OverviewRow(name, value, before, money)
            : new([name, money ? Money(value) : NumberText((int)value), NoDataCell, "—"]);
        var compared = new StaffLookupTable($"So với kỳ trước ({Date(previous.From)} – {Date(previous.To)})" +
            (comparison.IsPartial ? $" · {comparison.CurrentLabel.ToLower(Vietnamese)}, cùng số ngày" : "") + (note is null ? "" : $" · {note}"),
            ["Chỉ số", "Kỳ này", "Kỳ trước", "Thay đổi"],
            [
                Row("Lịch hẹn", current.Appointments, baseline.Appointments),
                Row("Lượt khám", current.Visits, baseline.Visits),
                Row("Doanh thu", current.Revenue, baseline.Revenue, money: true),
                Row("Lịch hẹn đã hủy", current.Cancelled, baseline.Cancelled),
                Row("Lịch hẹn vắng mặt", current.NoShows, baseline.NoShows)
            ]);
        var tables = new List<StaffLookupTable> { compared };
        if (comparison.IsPartial)
        {
            var full = await LoadOverviewAsync(comparison.FullPrevious, ct);
            var fullEmpty = noData is not null && full == new StaffOverview(0, 0, 0, 0, 0);
            string Cell(string value) => fullEmpty ? NoDataCell : value;
            tables.Add(new($"Tham khảo: {comparison.FullPreviousLabel}", ["Chỉ số", "Cả kỳ trước"],
            [
                new(["Lịch hẹn", Cell(NumberText(full.Appointments))]), new(["Lượt khám", Cell(NumberText(full.Visits))]),
                new(["Doanh thu", Cell(Money(full.Revenue))]), new(["Lịch hẹn đã hủy", Cell(NumberText(full.Cancelled))]),
                new(["Lịch hẹn vắng mặt", Cell(NumberText(full.NoShows))])
            ]));
        }
        return StaffTable(period,
            (comparison.IsPartial ? $"{comparison.CurrentLabel}: " : "") +
            $"{NumberText(current.Appointments)} lịch hẹn · {NumberText(current.Visits)} lượt khám · {Money(current.Revenue)} doanh thu · {NumberText(current.Cancelled)} lịch hủy · {NumberText(current.NoShows)} lịch vắng mặt." +
            (note is null ? "" : $" {note}."),
            tables.ToArray());
    }

    private async Task<AiToolExecutionResult> CompareStaffRevenueAsync(string query, CancellationToken ct)
    {
        var today = _clock.VietnamToday;
        if (StaffCopilotParameters.RevenuePeriods(query) is not { } terms ||
            StaffCopilotPeriod.Parse(terms.First, today, usePreviousYearForFutureMonth: true) is not { IsDefault: false } requested)
            return AiToolExecutionResult.Failed("STAFF_DATE_UNRECOGNIZED", "Hãy cho biết hai kỳ cần so sánh doanh thu.");
        var phrase = StaffCopilotPeriod.Phrase(terms.First);
        var requestedPrevious = Regex.IsMatch(terms.Second, @"\bky truoc\b", RegexOptions.CultureInvariant)
            ? phrase switch
            {
                "quy nay" => StaffCopilotPeriod.Parse("quy truoc", today),
                "thang nay" => StaffCopilotPeriod.Parse("thang truoc", today),
                _ => PreviousPeriod(requested)
            }
            : StaffCopilotPeriod.Parse(terms.Second, today, usePreviousYearForFutureMonth: true) is { IsDefault: false } named ? named : null;
        if (requestedPrevious is null)
            return AiToolExecutionResult.Failed("STAFF_DATE_UNRECOGNIZED", "Hãy cho biết hai kỳ cần so sánh doanh thu.");

        var comparison = StaffPeriodComparison.Build(requested, requestedPrevious, today, phrase);
        var (current, previous) = (comparison.Current, comparison.Previous);
        var amounts = await StaffPayments(current).Select(p => p.Amount).ToListAsync(ct);
        var baseline = await StaffPayments(previous).Select(p => p.Amount).ToListAsync(ct);
        var total = amounts.Sum();
        var earliest = await EarliestPaymentDateAsync(ct);
        var noData = StaffPeriodComparison.NoPreviousDataNote(earliest, previous.To, requested, requestedPrevious, phrase);
        var note = noData ?? StaffPeriodComparison.DataStartNote(earliest, previous);
        string[] columns = ["Chỉ số", comparison.IsPartial ? $"{comparison.CurrentLabel} ({current.Label})" : comparison.CurrentLabel,
            comparison.PreviousLabel, "Chênh lệch", "Thay đổi (%)"];
        StaffLookupRow[] rows = noData is null
            ? [RevenueComparisonRow("Doanh thu", total, baseline.Sum(), money: true),
                RevenueComparisonRow("Giao dịch", amounts.Count, baseline.Count, money: false)]
            : [new(["Doanh thu", Money(total), NoDataCell, "—", "—"]), new(["Giao dịch", NumberText(amounts.Count), NoDataCell, "—", "—"])];
        var summary = $"Doanh thu {Money(total)} từ {NumberText(amounts.Count)} giao dịch thành công.";
        if (comparison.IsPartial)
        {
            var full = await StaffPayments(comparison.FullPrevious).Select(p => p.Amount).ToListAsync(ct);
            var fullEmpty = noData is not null && full.Count == 0;
            summary = noData is not null
                ? $"{comparison.CurrentLabel}: doanh thu {Money(total)} từ {NumberText(amounts.Count)} giao dịch thành công."
                : $"{comparison.CurrentLabel}: doanh thu {Money(total)} từ {NumberText(amounts.Count)} giao dịch thành công, " +
                $"{ChangeText(total, baseline.Sum())} so với cùng số ngày kỳ trước ({Date(previous.From)} – {Date(previous.To)}: {Money(baseline.Sum())}). " +
                $"Tham khảo cả kỳ trước ({Date(comparison.FullPrevious.From)} – {Date(comparison.FullPrevious.To)}): {Money(full.Sum())} từ {NumberText(full.Count)} giao dịch.";
            columns = [.. columns, $"Tham khảo: cả kỳ trước ({comparison.FullPrevious.Label})"];
            rows = [rows[0] with { Cells = [.. rows[0].Cells, fullEmpty ? NoDataCell : Money(full.Sum())] },
                rows[1] with { Cells = [.. rows[1].Cells, fullEmpty ? NoDataCell : NumberText(full.Count)] }];
        }
        var tables = new[] { new StaffLookupTable("So sánh doanh thu", columns, rows) };
        if (note is not null) summary += $" {note}.";
        return StaffTable(current, summary, tables);
    }

    private const string NoDataCell = "Chưa có dữ liệu";

    private static string ChangeText(decimal value, decimal baseline) =>
        baseline == 0 ? (value == 0 ? "không đổi" : "kỳ so sánh bằng 0") :
        value >= baseline ? $"tăng {Percent(100 * (value - baseline) / baseline)}" : $"giảm {Percent(100 * (baseline - value) / baseline)}";

    private async Task<DateOnly?> EarliestCareDateAsync(CancellationToken ct)
    {
        var appointment = await _db.Appointments.AsNoTracking().MinAsync(a => (DateOnly?)a.AppointmentDate, ct);
        var visit = await _db.PatientVisits.AsNoTracking().MinAsync(v => (DateOnly?)v.VisitDate, ct);
        return appointment is null ? visit : visit is null ? appointment : appointment < visit ? appointment : visit;
    }

    private async Task<DateOnly?> EarliestPaymentDateAsync(CancellationToken ct)
    {
        var first = await _db.Payments.AsNoTracking().Where(p => p.Status == PaymentStatus.Succeeded).MinAsync(p => (DateTime?)p.ReceivedAtUtc, ct);
        return first is { } utc ? DateOnly.FromDateTime(_clock.ConvertUtcToVietnam(utc)) : null;
    }

    private static StaffLookupRow RevenueComparisonRow(string label, decimal value, decimal baseline, bool money)
    {
        string Format(decimal amount) => money ? Money(amount) : NumberText((int)amount);
        var difference = value - baseline;
        var change = baseline == 0 && difference != 0 ? "Kỳ gốc bằng 0" :
            Percent(baseline == 0 ? 0 : 100 * difference / baseline);
        return new([label, Format(value), Format(baseline), Format(difference), change]);
    }

    private async Task<AiToolExecutionResult> ListOpenVisitsAsync(StaffCopilotPeriod period, string query, int page, CancellationToken ct)
    {
        var visits = _db.PatientVisits.AsNoTracking()
            .Where(v => v.VisitDate >= period.From && v.VisitDate <= period.To && v.Status != VisitStatus.Cancelled &&
                v.Status != VisitStatus.Completed && v.Status != VisitStatus.NoShow && v.Status != VisitStatus.Transferred);
        var total = await visits.CountAsync(ct);
        var items = await visits.OrderBy(v => v.CheckedInAtUtc).ThenBy(v => v.Id)
            .Skip(StaffOffset(page)).Take(StaffPageSize).Select(v => new
            {
                Code = v.ShortCode ?? v.VisitCode, Patient = v.Patient.FullName, v.VisitDate, v.Status,
                OpenedAt = v.ConsultationStartedAtUtc ?? v.CheckedInAtUtc,
                Doctor = _db.Users.Where(u => v.AssignedDoctor != null && u.Id == v.AssignedDoctor.UserId)
                    .Select(u => u.FullName).FirstOrDefault()
            }).ToListAsync(ct);
        var now = _clock.VietnamNow;
        var rows = items.Select(v =>
        {
            var overdue = now - v.VisitDate.AddDays(1).ToDateTime(TimeOnly.MinValue);
            return new StaffLookupRow([v.Code, v.Patient, v.Doctor ?? "Chưa phân công",
                $"{_clock.ConvertUtcToVietnam(v.OpenedAt):dd/MM/yyyy HH:mm}",
                v.Status == VisitStatus.InConsultation && overdue >= TimeSpan.Zero ?
                    $"{NumberText((int)overdue.TotalHours)} giờ {overdue.Minutes} phút" : "—"]);
        }).ToArray();
        return StaffTable(period, total == 0 ? "Không có lượt khám đang mở." : $"Có {NumberText(total)} lượt khám đang mở.",
            [new("Lượt khám đang mở", ["Mã lượt khám", "Bệnh nhân", "Bác sĩ", "Mở từ", "Quá giờ"], rows)],
            query, NextStaffPage(page, total));
    }

    private async Task<StaffOverview> LoadOverviewAsync(StaffCopilotPeriod period, CancellationToken ct)
    {
        var appointments = _db.Appointments.AsNoTracking().Where(a => a.AppointmentDate >= period.From && a.AppointmentDate <= period.To);
        var counts = await appointments.GroupBy(a => a.Status).Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.Key, g => g.Count, ct);
        var visits = await _db.PatientVisits.CountAsync(v => v.VisitDate >= period.From && v.VisitDate <= period.To, ct);
        var amounts = await StaffPayments(period).Select(p => p.Amount).ToListAsync(ct);
        return new(counts.Values.Sum(), visits, amounts.Sum(), counts.GetValueOrDefault(AppointmentStatus.Cancelled),
            counts.GetValueOrDefault(AppointmentStatus.NoShow));
    }

    private static StaffLookupRow OverviewRow(string name, decimal current, decimal previous, bool money = false)
    {
        var change = current == previous ? "0%" : previous == 0 ? "Kỳ trước bằng 0"
            : $"{(current > previous ? "↑" : "↓")} {Percent(Math.Abs(current - previous) * 100 / previous)}";
        return new([name, money ? Money(current) : NumberText((int)current),
            money ? Money(previous) : NumberText((int)previous), change]);
    }

    private IQueryable<Payment> StaffPayments(StaffCopilotPeriod period)
    {
        var start = _clock.ConvertVietnamToUtc(period.From.ToDateTime(TimeOnly.MinValue));
        var end = _clock.ConvertVietnamToUtc(period.To.ToDateTime(TimeOnly.MaxValue));
        return _db.Payments.AsNoTracking().Where(p => p.Status == PaymentStatus.Succeeded && p.ReceivedAtUtc >= start && p.ReceivedAtUtc <= end);
    }

    private async Task<AiToolExecutionResult> GetStaffRevenueAsync(StaffCopilotPeriod period, string query, bool byDepartment, int page, CancellationToken ct)
    {
        var payments = await StaffPayments(period).Select(p => new
        {
            p.Amount,
            Department = p.Invoice.PatientVisit != null ? p.Invoice.PatientVisit.Department.Name :
                p.Invoice.Appointment != null && p.Invoice.Appointment.PatientVisit != null ? p.Invoice.Appointment.PatientVisit.Department.Name :
                p.Invoice.Appointment != null ? p.Invoice.Appointment.Specialty.Name :
                p.Invoice.HealthPackageRegistration != null ? p.Invoice.HealthPackageRegistration.PatientVisits
                    .OrderBy(v => v.CheckedInAtUtc).ThenBy(v => v.Id).Select(v => v.Department.Name).FirstOrDefault() ?? "Chưa xác định khoa" :
                "Chưa xác định khoa"
        }).ToListAsync(ct);
        var breakdown = payments.GroupBy(p => p.Department).Select(g => new { Name = g.Key, Total = g.Sum(p => p.Amount), Count = g.Count() })
            .OrderByDescending(g => g.Total).ThenBy(g => g.Name).ToArray();
        var rows = breakdown.Skip(StaffOffset(page)).Take(StaffPageSize)
            .Select(g => new StaffLookupRow([g.Name, Money(g.Total), NumberText(g.Count)])).ToArray();
        return StaffTable(period, $"Doanh thu {Money(payments.Sum(p => p.Amount))} từ {NumberText(payments.Count)} giao dịch thành công.",
            byDepartment ? [new("Doanh thu theo khoa", ["Khoa", "Doanh thu", "Giao dịch"], rows)] : [],
            query, byDepartment ? NextStaffPage(page, breakdown.Length) : null,
            [new("Mở báo cáo doanh thu", $"/admin/billing?fromDate={IsoDate(period.From)}&toDate={IsoDate(period.To)}")]);
    }

    private async Task<AiToolExecutionResult> AnalyzeNoShowsAsync(StaffCopilotPeriod period, string query, int page, CancellationToken ct)
    {
        var today = _clock.VietnamToday;
        var time = _clock.VietnamTime;
        var noon = new TimeOnly(12, 0);
        var evening = new TimeOnly(18, 0);
        var groups = await _db.Appointments.AsNoTracking().Where(a => a.AppointmentDate >= period.From && a.AppointmentDate <= period.To &&
                a.Status != AppointmentStatus.Cancelled &&
                (a.AppointmentDate < today || a.AppointmentDate == today && a.StartTime <= time))
            .GroupBy(a => new
            {
                a.Specialty.Name,
                Shift = a.StartTime < noon ? 0 : a.StartTime < evening ? 1 : 2
            })
            .Select(g => new { g.Key.Name, g.Key.Shift, Total = g.Count(), Absent = g.Count(a => a.Status == AppointmentStatus.NoShow) })
            .ToListAsync(ct);
        var byDepartment = groups.GroupBy(g => g.Name)
            .Select(g => new StaffAbsence(g.Key, null, g.Sum(r => r.Total), g.Sum(r => r.Absent)))
            .OrderByDescending(x => x.Rate).ThenByDescending(x => x.Absent).ThenBy(x => x.Name).ToArray();
        var byTime = groups.Select(g => new StaffAbsence(g.Name, g.Shift switch { 0 => "Sáng (trước 12:00)", 1 => "Chiều (12:00–17:59)", _ => "Tối (từ 18:00)" }, g.Total, g.Absent))
            .OrderByDescending(x => x.Rate).ThenByDescending(x => x.Absent).ThenBy(x => x.Name).ThenBy(x => x.Shift).ToArray();
        var tables = new[]
        {
            new StaffLookupTable("Theo chuyên khoa", ["Chuyên khoa", "Đến giờ hẹn", "Vắng mặt", "Tỉ lệ"], AbsenceRows(byDepartment, page, false)),
            new StaffLookupTable("Theo chuyên khoa và khung giờ", ["Chuyên khoa", "Khung giờ", "Đến giờ hẹn", "Vắng mặt", "Tỉ lệ"], AbsenceRows(byTime, page, true))
        };
        var total = groups.Sum(g => g.Total);
        var absent = groups.Sum(g => g.Absent);
        var summary = total == 0 ? "Chưa có lịch hẹn đến giờ trong kỳ." :
            $"{NumberText(absent)}/{NumberText(total)} lịch đã đến giờ bị vắng mặt ({Percent(100m * absent / total)}). Đã bỏ qua lịch hủy.";
        if (absent > 0)
            summary += $" {byDepartment[0].Name} có tỉ lệ cao nhất ({Percent(byDepartment[0].Rate)}).";

        string[] suggestions = absent switch
        {
            > 0 =>
            [
                $"Ưu tiên nhắc lịch trước 24 giờ cho {byDepartment[0].Name}, nơi có tỉ lệ vắng mặt {Percent(byDepartment[0].Rate)}.",
                $"Thử xác nhận lại lịch ở khung {byTime[0].Shift!.ToLower(Vietnamese)} của {byTime[0].Name} ({byTime[0].Absent}/{byTime[0].Total} lịch vắng mặt).",
                "Cho bệnh nhân cách báo đổi hoặc hủy lịch trong tin nhắc để giải phóng khung giờ sớm."
            ],
            _ when total > 0 => ["Duy trì nhắc lịch hiện tại.", "Tiếp tục theo dõi tỉ lệ theo khoa và khung giờ trong kỳ sau."],
            _ => ["Thu thập đủ lịch đã đến giờ trong kỳ dài hơn trước khi so sánh các khoa.", "Theo dõi số lịch vắng mặt cùng số lịch đã đến giờ cho từng khung giờ."]
        };
        return StaffTable(period, summary, tables, query, NextStaffPage(page, byTime.Length), suggestions: suggestions);
    }

    private static StaffLookupRow[] AbsenceRows(StaffAbsence[] data, int page, bool showShift) =>
        data.Skip(StaffOffset(page)).Take(StaffPageSize).Select(x => new StaffLookupRow(showShift
            ? [x.Name, x.Shift!, NumberText(x.Total), NumberText(x.Absent), Percent(x.Rate)]
            : [x.Name, NumberText(x.Total), NumberText(x.Absent), Percent(x.Rate)])).ToArray();

    private sealed record StaffOverview(int Appointments, int Visits, decimal Revenue, int Cancelled, int NoShows);
    private sealed record StaffAbsence(string Name, string? Shift, int Total, int Absent)
    {
        public decimal Rate => 100m * Absent / Total;
    }
}
