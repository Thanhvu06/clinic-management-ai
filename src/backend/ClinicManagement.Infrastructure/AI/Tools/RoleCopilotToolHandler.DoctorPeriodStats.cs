using System.Text.RegularExpressions;
using ClinicManagement.Application.AI.Conversation;
using ClinicManagement.Application.AI.Tools;
using ClinicManagement.Domain.Enums;
using ClinicManagement.Infrastructure.AI.Planning;
using Microsoft.EntityFrameworkCore;

namespace ClinicManagement.Infrastructure.AI.Tools;

internal sealed record StaffLookupMetric(string Label, string Value, string? Hint = null);

public sealed partial class RoleCopilotToolHandler
{
    private static readonly VisitStatus[] DoneVisitStatuses =
        [VisitStatus.Completed, VisitStatus.ConsultationCompleted, VisitStatus.InPharmacy, VisitStatus.InBilling];
    private static readonly VisitStatus[] ActiveVisitStatuses =
        [VisitStatus.InConsultation, VisitStatus.WaitingForDiagnostics, VisitStatus.ResultsReady];

    private async Task<AiToolExecutionResult> GetDoctorPeriodStatsAsync(AiToolExecutionContext context, HashSet<long> facilities,
        string query, CancellationToken ct)
    {
        var today = _clock.VietnamToday;
        StaffCopilotPeriod current, previous;
        var terms = Regex.Split(query, @"\b(?:so voi|voi)\b", RegexOptions.CultureInvariant);
        if (terms.Length == 2 && StaffCopilotPeriod.Parse(terms[0], today) is { IsDefault: false } first &&
            StaffCopilotPeriod.Parse(terms[1], today) is { IsDefault: false } second)
        {
            (current, previous) = first.From >= second.From ? (first, second) : (second, first);
        }
        else if (StaffCopilotPeriod.Parse(query, today) is { } parsed)
        {
            current = parsed.IsDefault ? StaffCopilotPeriod.Parse("thang nay", today)! : parsed;
            previous = PreviousPeriod(current);
        }
        else
        {
            return AiToolExecutionResult.Failed("STAFF_DATE_UNRECOGNIZED",
                "Tôi chưa xác định được kỳ thống kê. Hãy hỏi theo tuần này, tháng này, quý này hoặc một khoảng ngày cụ thể.");
        }

        var comparison = StaffPeriodComparison.Build(current, previous, today);
        var (requested, requestedPrevious) = (current, previous);
        (current, previous) = (comparison.Current, comparison.Previous);
        var now = await LoadDoctorPeriodStatsAsync(context, facilities, current, ct);
        var before = await LoadDoctorPeriodStatsAsync(context, facilities, previous, ct);
        var earliest = await EarliestCareDateAsync(ct);
        var noData = StaffPeriodComparison.NoPreviousDataNote(earliest, previous.To, requested, requestedPrevious);
        var note = noData ?? StaffPeriodComparison.DataStartNote(earliest, previous);
        var summary = $"Tổng {NumberText(now.Total)} ca · Đã khám xong {NumberText(now.Done)} · Vắng mặt {NumberText(now.NoShow)} · " +
            $"Đã hủy {NumberText(now.Cancelled)} · Đang khám {NumberText(now.InProgress)}" +
            (now.Other > 0 ? $" · Chờ khám/khác {NumberText(now.Other)}" : "") + ". " +
            (now.AverageMinutes is { } minutes ? $"Thời gian khám trung bình {Minutes(minutes)}." : "Chưa đủ dữ liệu thời gian khám.") +
            $" {NumberText(now.ReturningPatients)} bệnh nhân tái khám." +
            (!comparison.IsPartial ? "" : noData is null ? $" {comparison.CurrentLabel}, so với cùng số ngày kỳ trước." : $" {comparison.CurrentLabel}.") +
            (note is null ? "" : $" {note}.");
        StaffLookupRow Count(string label, int value, int baseline) => noData is null
            ? CountRow(label, value, baseline) : new([label, NumberText(value), NoDataCell, "—", "—"]);
        var compared = new StaffLookupTable($"So với kỳ trước ({Date(previous.From)} – {Date(previous.To)})" +
            (comparison.IsPartial ? " · cùng số ngày" : "") + (note is null ? "" : $" · {note}"),
            ["Chỉ số", "Kỳ này", "Kỳ trước", "Chênh lệch", "Thay đổi (%)"],
            [
                Count("Tổng ca", now.Total, before.Total), Count("Đã khám xong", now.Done, before.Done),
                Count("Vắng mặt", now.NoShow, before.NoShow), Count("Đã hủy", now.Cancelled, before.Cancelled),
                Count("Đang khám", now.InProgress, before.InProgress), Count("Chờ khám/khác", now.Other, before.Other),
                noData is null ? DurationRow(now.AverageMinutes, before.AverageMinutes)
                    : new(["Thời gian khám trung bình", now.AverageMinutes is { } m ? Minutes(m) : "Chưa có dữ liệu", NoDataCell, "—", "—"]),
                noData is not null ? Count("Bệnh nhân tái khám", now.ReturningPatients, before.ReturningPatients)
                : note is null ? CountRow("Bệnh nhân tái khám", now.ReturningPatients, before.ReturningPatients)
                    : new(["Bệnh nhân tái khám", NumberText(now.ReturningPatients), NumberText(before.ReturningPatients), "—", "Không so sánh được"])
            ]);
        if (Regex.IsMatch(query, @"\b(?:chan doan|nhom benh)\b"))
            summary += now.Diagnoses.Length == 0 ? " Chưa ghi nhận chẩn đoán trong kỳ." :
                $" Chẩn đoán thường gặp: {string.Join(", ", now.Diagnoses.Select(d => $"{d.Name} ({NumberText(d.Count)} ca)"))}.";
        var diagnoses = new StaffLookupTable("Top 5 chẩn đoán", ["Chẩn đoán", "Số ca"],
            now.Diagnoses.Select(d => new StaffLookupRow([d.Name, NumberText(d.Count)])).ToArray());
        var medicines = new StaffLookupTable("Top 5 thuốc đã kê", ["Thuốc", "Số đơn", "Tổng số lượng"],
            now.Medicines.Select(m => new StaffLookupRow([m.Name, NumberText(m.Prescriptions), NumberText(m.Quantity)])).ToArray());
        StaffLookupMetric Metric(string label, int value, int baseline) =>
            new(label, NumberText(value), noData is null ? $"Kỳ trước {NumberText(baseline)} · {Difference(value - baseline)}" : "Kỳ trước chưa có dữ liệu");
        var tables = new List<StaffLookupTable> { compared, diagnoses, medicines };
        if (comparison.IsPartial)
        {
            var full = await LoadDoctorPeriodStatsAsync(context, facilities, comparison.FullPrevious, ct);
            string Cell(int value) => noData is not null && full.Total == 0 ? NoDataCell : NumberText(value);
            tables.Insert(1, new($"Tham khảo: {comparison.FullPreviousLabel}", ["Chỉ số", "Cả kỳ trước"],
            [
                new(["Tổng ca", Cell(full.Total)]), new(["Đã khám xong", Cell(full.Done)]),
                new(["Vắng mặt", Cell(full.NoShow)]), new(["Đã hủy", Cell(full.Cancelled)])
            ]));
        }
        return StaffTable(current, summary, tables.ToArray(),
            metrics:
            [
                Metric("Đã khám xong", now.Done, before.Done), Metric("Vắng mặt", now.NoShow, before.NoShow),
                Metric("Đã hủy", now.Cancelled, before.Cancelled), Metric("Đang khám", now.InProgress, before.InProgress)
            ]);
    }

    internal static StaffCopilotPeriod PreviousPeriod(StaffCopilotPeriod period)
    {
        var sameMonth = period.From.Year == period.To.Year && period.From.Month == period.To.Month;
        var week = period.To.DayNumber - period.From.DayNumber == 6 && period.From.DayOfWeek == DayOfWeek.Monday;
        var months = week || period.From.Day != 1 || period.From == period.To ? 0
            : (period.From.Month - 1) % 3 == 0 && period.To.Year == period.From.Year && period.To.Month - period.From.Month is 1 or 2 ? 3
            : sameMonth ? 1 : 0;
        if (months == 0)
        {
            var days = period.To.DayNumber - period.From.DayNumber + 1;
            return new(period.From.AddDays(-days), period.From.AddDays(-1));
        }
        var from = period.From.AddMonths(-months);
        var endOfMonth = period.To.Day == DateTime.DaysInMonth(period.To.Year, period.To.Month);
        var shifted = period.To.AddMonths(-months);
        var to = endOfMonth ? new DateOnly(shifted.Year, shifted.Month, DateTime.DaysInMonth(shifted.Year, shifted.Month)) : shifted;
        return new(from, to);
    }

    private async Task<DoctorPeriodStats> LoadDoctorPeriodStatsAsync(AiToolExecutionContext context, HashSet<long> facilities,
        StaffCopilotPeriod period, CancellationToken ct)
    {
        var allVisits = DoctorVisits(context, facilities);
        var allAppointments = DoctorAppointments(context, facilities);
        var visits = allVisits.Where(v => v.VisitDate >= period.From && v.VisitDate <= period.To);
        var appointments = allAppointments.Where(a => a.AppointmentDate >= period.From && a.AppointmentDate <= period.To);

        var visitStates = await visits.GroupBy(v => v.Status).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct);
        var appointmentStates = await appointments.GroupBy(a => a.Status).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct);
        int Visits(Func<VisitStatus, bool> match) => visitStates.Where(s => match(s.Key)).Sum(s => s.Count);
        int Appointments(Func<AppointmentStatus, bool> match) => appointmentStates.Where(s => match(s.Key)).Sum(s => s.Count);
        var total = visitStates.Sum(s => s.Count) + appointmentStates.Sum(s => s.Count);
        var done = Visits(DoneVisitStatuses.Contains) + Appointments(s => s == AppointmentStatus.Completed);
        var noShow = Visits(s => s == VisitStatus.NoShow) + Appointments(s => s == AppointmentStatus.NoShow);
        var cancelled = Visits(s => s == VisitStatus.Cancelled) + Appointments(s => s == AppointmentStatus.Cancelled);
        var active = Visits(ActiveVisitStatuses.Contains) + Appointments(s => s == AppointmentStatus.InConsultation);

        var timings = await visits.Where(v => v.ConsultationStartedAtUtc != null)
            .Select(v => new
            {
                Start = v.ConsultationStartedAtUtc!.Value,
                Summary = v.VisitSummary == null ? null : v.VisitSummary.CompletedAtUtc,
                v.CompletedAtUtc
            }).ToListAsync(ct);
        var durations = timings.Select(t => ((t.Summary ?? t.CompletedAtUtc) - t.Start)?.TotalMinutes)
            .Where(m => m is > 0 and <= 24 * 60).Select(m => m!.Value).ToArray();

        var summaries = await _db.VisitSummaries.AsNoTracking()
            .Where(s => s.Doctor.UserId == context.ActorId && s.Diagnosis != null && s.Diagnosis != "" &&
                (s.PatientVisitId.HasValue ? visits.Any(v => v.Id == s.PatientVisitId) : appointments.Any(a => a.Id == s.AppointmentId)))
            .Select(s => new { s.DiagnosisCode, s.Diagnosis }).ToListAsync(ct);
        var diagnoses = summaries
            .GroupBy(s => string.IsNullOrWhiteSpace(s.DiagnosisCode)
                ? AiTextNormalizer.NormalizeForComparison(s.Diagnosis) : s.DiagnosisCode!.Trim().ToUpperInvariant())
            .Select(g => (Name: g.First().DiagnosisCode is { Length: > 0 } code ? $"{code.Trim().ToUpperInvariant()} · {g.First().Diagnosis!.Trim()}" : g.First().Diagnosis!.Trim(),
                Count: g.Count()))
            .OrderByDescending(d => d.Count).ThenBy(d => d.Name, StringComparer.Ordinal).Take(5).ToArray();

        var items = await _db.PrescriptionItems.AsNoTracking()
            .Where(i => i.Prescription!.Doctor != null && i.Prescription.Doctor.UserId == context.ActorId &&
                i.Prescription.Status != PrescriptionStatus.Draft && i.Prescription.Status != PrescriptionStatus.Cancelled &&
                (i.Prescription.PatientVisitId.HasValue
                    ? visits.Any(v => v.Id == i.Prescription.PatientVisitId)
                    : i.Prescription.AppointmentId.HasValue && appointments.Any(a => a.Id == i.Prescription.AppointmentId)))
            .Select(i => new { i.PrescriptionId, i.MedicineId, Name = i.Medicine == null ? "Thuốc" : i.Medicine.Name, i.Quantity })
            .ToListAsync(ct);
        var medicines = items.GroupBy(i => i.MedicineId)
            .Select(g => (Name: g.First().Name, Prescriptions: g.Select(i => i.PrescriptionId).Distinct().Count(), Quantity: g.Sum(i => i.Quantity)))
            .OrderByDescending(m => m.Prescriptions).ThenByDescending(m => m.Quantity).ThenBy(m => m.Name, StringComparer.Ordinal)
            .Take(5).ToArray();

        var seen = await visits.Where(v => DoneVisitStatuses.Contains(v.Status)).Select(v => v.PatientId)
            .Concat(appointments.Where(a => a.Status == AppointmentStatus.Completed).Select(a => a.PatientId))
            .Distinct().ToListAsync(ct);
        var returning = seen.Count == 0 ? 0 : await allVisits
            .Where(v => v.VisitDate < period.From && DoneVisitStatuses.Contains(v.Status) && seen.Contains(v.PatientId)).Select(v => v.PatientId)
            .Concat(allAppointments.Where(a => a.AppointmentDate < period.From && a.Status == AppointmentStatus.Completed && seen.Contains(a.PatientId))
                .Select(a => a.PatientId))
            .Distinct().CountAsync(ct);

        return new(total, done, noShow, cancelled, active, total - done - noShow - cancelled - active,
            durations.Length == 0 ? null : (decimal)durations.Average(), returning, diagnoses, medicines);
    }

    private static StaffLookupRow CountRow(string label, int value, int baseline) =>
        new([label, NumberText(value), NumberText(baseline), Difference(value - baseline), Change(value, baseline)]);

    private static StaffLookupRow DurationRow(decimal? value, decimal? baseline) =>
        new(["Thời gian khám trung bình", value is { } v ? Minutes(v) : "Chưa có dữ liệu", baseline is { } b ? Minutes(b) : "Chưa có dữ liệu",
            value is { } x && baseline is { } y ? $"{(x - y >= 0 ? "+" : "−")}{Minutes(Math.Abs(x - y))}" : "—",
            value is { } p && baseline is { } q ? Change(p, q) : "—"]);

    private static string Difference(int value) => value > 0 ? $"+{NumberText(value)}" : value < 0 ? $"−{NumberText(-value)}" : "0";

    private static string Change(decimal value, decimal baseline) =>
        value == baseline ? "0%" : baseline == 0 ? "Kỳ trước bằng 0"
            : $"{(value > baseline ? "+" : "−")}{Percent(Math.Abs(value - baseline) * 100 / baseline)}";

    private static string Minutes(decimal minutes) => $"{Math.Round(minutes, 1).ToString("0.#", Vietnamese)} phút";

    private sealed record DoctorPeriodStats(int Total, int Done, int NoShow, int Cancelled, int InProgress, int Other,
        decimal? AverageMinutes, int ReturningPatients, (string Name, int Count)[] Diagnoses,
        (string Name, int Prescriptions, int Quantity)[] Medicines);
}
