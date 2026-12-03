using ClinicManagement.Application.AI.Tools;
using ClinicManagement.Application.AI.Unanswered;
using ClinicManagement.Domain.Enums;
using ClinicManagement.Infrastructure.AI.Planning;
using ClinicManagement.Infrastructure.AI.Unanswered;
using ClinicManagement.Infrastructure.Expiry;
using ClinicManagement.Infrastructure.Pharmacy;
using Microsoft.EntityFrameworkCore;

namespace ClinicManagement.Infrastructure.AI.Tools;

public sealed partial class RoleCopilotToolHandler
{
    internal const int MinNoShowSample = 20;
    internal const int MinGroupNoShowSample = 5;
    internal const int MinDepartmentSlots = 10;
    internal const decimal OverloadedFillRate = 85m;
    internal const decimal IdleFillRate = 20m;
    internal const int OverdueVisitsPerDoctor = 2;

    private async Task<AiToolExecutionResult> ListUnansweredQuestionsAsync(StaffCopilotPeriod period, CancellationToken ct)
    {
        var report = await AiUnansweredReport.BuildAsync(_db, _clock, new AiUnansweredQuery(period.From, period.To), ct);
        var summary = report.Total == 0
            ? "Chưa ghi nhận câu hỏi nào trợ lý không trả lời được trong kỳ."
            : $"{NumberText(report.Total)} lượt chưa trả lời được, gộp thành {NumberText(report.Groups.Count)} nhóm câu · " +
              $"Không hiểu {NumberText(report.Unclear)} · Không hỗ trợ {NumberText(report.Unsupported)} · Thiếu thông tin {NumberText(report.MissingInfo)} · Lỗi {NumberText(report.Error)}.";
        var rows = report.Groups.Take(10).Select(g => new StaffLookupRow(
        [
            g.Question, NumberText(g.Count), string.Join(", ", g.Outcomes.Select(AiUnansweredOutcomes.Label)),
            string.Join(", ", g.Roles.Select(AiUnansweredReport.RoleLabel)), g.IntentGroup
        ])).ToArray();
        return StaffTable(period, summary,
            report.Total == 0 ? [] : [new("Nhóm câu hỏi gặp nhiều nhất", ["Câu hỏi (đã che)", "Số lần", "Loại", "Vai trò", "Nhóm ý định"], rows)],
            actions: [new("Mở trang câu hỏi chưa trả lời được", $"/admin/ai-unanswered?fromDate={IsoDate(period.From)}&toDate={IsoDate(period.To)}")]);
    }

    private async Task<AiToolExecutionResult> GetOperationalSuggestionsAsync(StaffCopilotPeriod period, CancellationToken ct)
    {
        var insights = new List<StaffLookupRow>();
        var notes = new List<StaffLookupRow>();
        await AddNoShowInsightsAsync(period, insights, notes, ct);
        await AddDepartmentLoadInsightsAsync(period, insights, notes, ct);
        await AddExpiredPendingInsightAsync(period, insights, ct);
        await AddOverdueVisitInsightsAsync(period, insights, ct);
        await AddLowStockInsightAsync(insights, notes, ct);

        var summary = insights.Count > 0
            ? $"{NumberText(insights.Count)} gợi ý cần xem trong kỳ, mỗi gợi ý kèm số liệu làm căn cứ."
            : notes.Count > 0
                ? "Chưa có gợi ý nào: một số quy tắc chưa đủ dữ liệu để đánh giá, các quy tắc còn lại không phát hiện vấn đề."
                : "Không phát hiện điểm cần cải thiện theo các quy tắc vận hành trong kỳ.";
        var tables = new List<StaffLookupTable>();
        if (insights.Count > 0) tables.Add(new("Gợi ý vận hành", ["Nhóm", "Gợi ý", "Căn cứ số liệu"], insights));
        if (notes.Count > 0) tables.Add(new("Chưa đủ dữ liệu", ["Nhóm", "Lý do"], notes));
        return StaffTable(period, summary, tables.ToArray());
    }

    private async Task AddNoShowInsightsAsync(StaffCopilotPeriod period, List<StaffLookupRow> insights, List<StaffLookupRow> notes,
        CancellationToken ct)
    {
        var today = _clock.VietnamToday;
        var time = _clock.VietnamTime;
        var noon = new TimeOnly(12, 0);
        var evening = new TimeOnly(18, 0);
        var groups = await _db.Appointments.AsNoTracking().Where(a => a.AppointmentDate >= period.From && a.AppointmentDate <= period.To &&
                a.Status != AppointmentStatus.Cancelled && (a.AppointmentDate < today || a.AppointmentDate == today && a.StartTime <= time))
            .GroupBy(a => new { a.Specialty.Name, Shift = a.StartTime < noon ? 0 : a.StartTime < evening ? 1 : 2 })
            .Select(g => new { g.Key.Name, g.Key.Shift, Total = g.Count(), Absent = g.Count(a => a.Status == AppointmentStatus.NoShow) })
            .ToListAsync(ct);
        var total = groups.Sum(g => g.Total);
        if (total < MinNoShowSample)
        {
            notes.Add(new(["Vắng mặt theo khoa, khung giờ",
                $"Cần ít nhất {NumberText(MinNoShowSample)} lịch đã đến giờ, kỳ này có {NumberText(total)}."]));
            return;
        }
        var overall = 100m * groups.Sum(g => g.Absent) / total;
        foreach (var group in groups.Where(g => g.Total >= MinGroupNoShowSample && g.Absent >= 2)
                     .Select(g => new { g.Name, g.Shift, g.Total, g.Absent, Rate = 100m * g.Absent / g.Total })
                     .Where(g => g.Rate >= overall + 10 && g.Rate >= overall * 1.5m)
                     .OrderByDescending(g => g.Rate).ThenByDescending(g => g.Absent).ThenBy(g => g.Name).Take(3))
        {
            var shift = group.Shift switch { 0 => "buổi sáng", 1 => "buổi chiều", _ => "buổi tối" };
            insights.Add(new(["Vắng mặt", $"Nhắc lịch hoặc gọi xác nhận lại cho {group.Name}, {shift}.",
                $"{NumberText(group.Absent)}/{NumberText(group.Total)} lịch vắng mặt ({Percent(group.Rate)}), mức chung {Percent(overall)}."]));
        }
    }

    private async Task AddDepartmentLoadInsightsAsync(StaffCopilotPeriod period, List<StaffLookupRow> insights, List<StaffLookupRow> notes,
        CancellationToken ct)
    {
        var slots = await _db.AppointmentSlots.AsNoTracking().Where(s => s.SlotDate >= period.From && s.SlotDate <= period.To)
            .Select(s => new
            {
                Department = s.Doctor.DoctorSpecialties.OrderByDescending(d => d.IsPrimary).ThenBy(d => d.SpecialtyId)
                    .Select(d => d.Specialty.Name).FirstOrDefault(),
                Booked = s.Appointments.Any(a => a.Status != AppointmentStatus.Cancelled)
            }).ToListAsync(ct);
        var departments = slots.Where(s => s.Department != null).GroupBy(s => s.Department!)
            .Select(g => new { Name = g.Key, Total = g.Count(), Booked = g.Count(s => s.Booked) })
            .Where(g => g.Total >= MinDepartmentSlots)
            .Select(g => new { g.Name, g.Total, g.Booked, Rate = 100m * g.Booked / g.Total }).ToArray();
        if (departments.Length == 0)
        {
            notes.Add(new(["Khoa quá tải, khoa trống",
                $"Chưa có khoa nào đủ {NumberText(MinDepartmentSlots)} khung giờ khám trong kỳ để tính tỉ lệ lấp."]));
            return;
        }
        foreach (var d in departments.Where(d => d.Rate >= OverloadedFillRate).OrderByDescending(d => d.Rate).ThenBy(d => d.Name).Take(3))
            insights.Add(new(["Khoa quá tải", $"Mở thêm ca hoặc điều phối bác sĩ cho {d.Name}.",
                $"Đã lấp {NumberText(d.Booked)}/{NumberText(d.Total)} khung giờ ({Percent(d.Rate)})."]));
        foreach (var d in departments.Where(d => d.Rate <= IdleFillRate).OrderBy(d => d.Rate).ThenBy(d => d.Name).Take(3))
            insights.Add(new(["Khoa trống", $"Cân nhắc giảm ca hoặc giới thiệu dịch vụ của {d.Name}.",
                $"Mới lấp {NumberText(d.Booked)}/{NumberText(d.Total)} khung giờ ({Percent(d.Rate)})."]));
    }

    private async Task AddExpiredPendingInsightAsync(StaffCopilotPeriod period, List<StaffLookupRow> insights, CancellationToken ct)
    {
        var from = _clock.ConvertVietnamToUtc(period.From.ToDateTime(TimeOnly.MinValue));
        var to = _clock.ConvertVietnamToUtc(period.To.AddDays(1).ToDateTime(TimeOnly.MinValue));
        var expired = await _db.AppointmentHistories.AsNoTracking()
            .Where(h => h.Note == PendingAppointmentExpiryRule.Reason && h.NewStatus == AppointmentStatus.Cancelled &&
                h.OldStatus == AppointmentStatus.Pending && h.PerformedByUserId == null && h.CreatedAt >= from && h.CreatedAt < to)
            .GroupBy(h => h.Appointment.Specialty.Name).Select(g => new { Name = g.Key, Count = g.Count() }).ToListAsync(ct);
        var count = expired.Sum(x => x.Count);
        if (count == 0) return;
        var top = expired.OrderByDescending(x => x.Count).ThenBy(x => x.Name).First();
        insights.Add(new(["Lịch chờ xác nhận tự hủy", $"Xác nhận lịch chờ sớm hơn, ưu tiên {top.Name}.",
            $"{NumberText(count)} lịch bị tự hủy vì quá hạn xác nhận; nhiều nhất {top.Name} ({NumberText(top.Count)})."]));
    }

    private async Task AddOverdueVisitInsightsAsync(StaffCopilotPeriod period, List<StaffLookupRow> insights, CancellationToken ct)
    {
        var today = _clock.VietnamToday;
        var overdue = await _db.PatientVisits.AsNoTracking()
            .Where(v => v.VisitDate >= period.From && v.VisitDate <= period.To && v.VisitDate < today && v.AssignedDoctorId != null &&
                (v.Status == VisitStatus.InConsultation || v.Status == VisitStatus.WaitingForDiagnostics || v.Status == VisitStatus.ResultsReady))
            .GroupBy(v => v.AssignedDoctorId!.Value).Select(g => new { DoctorId = g.Key, Count = g.Count() })
            .Where(g => g.Count >= OverdueVisitsPerDoctor).ToListAsync(ct);
        if (overdue.Count == 0) return;
        var ids = overdue.Select(o => o.DoctorId).ToArray();
        var names = await _db.Doctors.AsNoTracking().Where(d => ids.Contains(d.Id))
            .Select(d => new { d.Id, Name = _db.Users.Where(u => u.Id == d.UserId).Select(u => u.FullName).FirstOrDefault() })
            .ToDictionaryAsync(d => d.Id, d => d.Name, ct);
        foreach (var o in overdue.OrderByDescending(o => o.Count).ThenBy(o => names.GetValueOrDefault(o.DoctorId)).Take(3))
        {
            var name = names.GetValueOrDefault(o.DoctorId) ?? "Bác sĩ chưa có tên";
            insights.Add(new(["Lượt khám mở quá giờ", $"Nhắc {name} hoàn tất các lượt khám còn mở.",
                $"{NumberText(o.Count)} lượt khám từ ngày trước vẫn chưa hoàn tất."]));
        }
    }

    private async Task AddLowStockInsightAsync(List<StaffLookupRow> insights, List<StaffLookupRow> notes, CancellationToken ct)
    {
        var active = _db.Medicines.AsNoTracking().Where(m => m.IsActive);
        if (!await active.AnyAsync(ct))
        {
            notes.Add(new(["Thuốc sắp hết", "Chưa có thuốc đang kinh doanh trong danh mục."]));
            return;
        }
        var low = await active.WithUsableStock(_db, _clock.VietnamToday).Where(s => s.Quantity <= s.Medicine.ReorderLevel)
            .Select(s => new { s.Medicine.Name, s.Medicine.Unit, s.Quantity, s.Medicine.ReorderLevel }).ToListAsync(ct);
        if (low.Count == 0) return;
        var shown = low.OrderBy(m => m.Quantity).ThenBy(m => m.Name).Take(5)
            .Select(m => $"{m.Name} còn {NumberText(m.Quantity)}/{NumberText(m.ReorderLevel)} {m.Unit}".TrimEnd());
        insights.Add(new(["Thuốc sắp hết", "Lập phiếu nhập cho các thuốc đã chạm mức đặt lại.",
            $"{NumberText(low.Count)} thuốc ở mức đặt lại hoặc thấp hơn: {string.Join("; ", shown)}."]));
    }
}
