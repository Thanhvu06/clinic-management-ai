using System.Text.RegularExpressions;
using ClinicManagement.Application.AI.Tools;
using ClinicManagement.Domain.Enums;
using ClinicManagement.Infrastructure.AI.Planning;
using Microsoft.EntityFrameworkCore;

namespace ClinicManagement.Infrastructure.AI.Tools;

public sealed partial class RoleCopilotToolHandler
{
    private async Task<AiToolExecutionResult> ListAdminLeavesAsync(StaffCopilotPeriod period, string query, int page, CancellationToken ct)
    {
        var start = period.From.ToDateTime(TimeOnly.MinValue);
        var end = period.To.ToDateTime(TimeOnly.MaxValue);
        var leaves = _db.DoctorLeaveRequests.AsNoTracking().Where(l =>
            l.StartDateTime <= end && l.EndDateTime > start &&
            (l.Status == DoctorLeaveRequestStatus.Approved || l.Status == DoctorLeaveRequestStatus.Pending));
        var total = await leaves.CountAsync(ct);
        var items = await leaves.OrderBy(l => l.StartDateTime).ThenBy(l => l.Id)
            .Skip(StaffOffset(page)).Take(StaffPageSize)
            .Select(l => new
            {
                l.StartDateTime, l.EndDateTime, l.Status,
                Doctor = _db.Users.Where(u => u.Id == l.Doctor.UserId).Select(u => u.FullName).FirstOrDefault()
            }).ToListAsync(ct);
        var rows = items.Select(l => new StaffLookupRow([
            l.Doctor ?? "Chưa ghi nhận", l.StartDateTime.ToString("dd/MM/yyyy HH:mm", Vietnamese),
            l.EndDateTime.ToString("dd/MM/yyyy HH:mm", Vietnamese),
            l.Status == DoctorLeaveRequestStatus.Approved ? "Đã duyệt" : "Chờ duyệt"
        ])).ToArray();
        var summary = total == 0 ? "Không có đơn nghỉ phép đã duyệt hoặc chờ duyệt trong kỳ." :
            $"Có {NumberText(total)} đơn nghỉ phép đã duyệt hoặc chờ duyệt. " +
            string.Join(", ", items.Select(l => l.Doctor).OfType<string>().Distinct()) + ".";
        return StaffTable(period, summary, [new("Nghỉ phép bác sĩ", ["Bác sĩ", "Bắt đầu", "Kết thúc", "Trạng thái"], rows)],
            query, NextStaffPage(page, total));
    }

    private async Task<AiToolExecutionResult> RankDepartmentOccupancyAsync(StaffCopilotPeriod period, string query, int page, CancellationToken ct)
    {
        var appointments = _db.Appointments.AsNoTracking().Where(a => a.AppointmentDate >= period.From && a.AppointmentDate <= period.To &&
            a.Status != AppointmentStatus.Cancelled);
        var counts = await appointments.GroupBy(a => a.SpecialtyId)
            .Select(g => new { Id = g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Id, x => x.Count, ct);
        var capacity = from slot in _db.AppointmentSlots.AsNoTracking()
                       join assignment in _db.Set<ClinicManagement.Domain.Entities.DoctorSpecialty>().AsNoTracking()
                           on slot.DoctorId equals assignment.DoctorId
                       where slot.SlotDate >= period.From && slot.SlotDate <= period.To
                       select new { slot.Id, assignment.SpecialtyId };
        var slotCounts = await capacity.GroupBy(s => s.SpecialtyId)
            .Select(g => new { Id = g.Key, Total = g.Count() }).ToDictionaryAsync(s => s.Id, s => s.Total, ct);
        var occupiedSlots = await (
            from a in appointments
            join slot in capacity on new { Id = a.AppointmentSlotId, a.SpecialtyId } equals new { slot.Id, slot.SpecialtyId }
            select new { slot.SpecialtyId, slot.Id }).Distinct().GroupBy(s => s.SpecialtyId)
            .Select(g => new { Id = g.Key, Filled = g.Count() }).ToDictionaryAsync(s => s.Id, s => s.Filled, ct);
        var specialties = await _db.Specialties.AsNoTracking().Where(s => s.IsActive).Select(s => new { s.Id, s.Name }).ToListAsync(ct);
        var byOccupancy = Regex.IsMatch(query, @"\b(?:ti le|ty le|lap day|lap slot|lap khung gio)\b");
        var ranking = specialties.Select(s => new DepartmentOccupancy(s.Name, counts.GetValueOrDefault(s.Id),
            slotCounts.GetValueOrDefault(s.Id), occupiedSlots.GetValueOrDefault(s.Id))).Where(s => s.Slots > 0 || s.Appointments > 0)
            .OrderByDescending(s => byOccupancy ? s.Rate : s.Appointments)
            .ThenByDescending(s => byOccupancy ? s.Appointments : s.Rate).ThenBy(s => s.Name).ToArray();
        var rows = ranking.Skip(StaffOffset(page)).Take(StaffPageSize)
            .Select(s => new StaffLookupRow([s.Name, NumberText(s.Appointments), NumberText(s.Slots), NumberText(s.Filled),
                s.Rate is { } rate ? Percent(rate) : "Chưa có khung giờ"])).ToArray();
        var first = ranking.FirstOrDefault();
        var summary = first is null ? "Không có lịch hẹn hoặc khung giờ trong kỳ." :
            $"{first.Name} đứng đầu bảng xếp hạng với {NumberText(first.Appointments)} lịch hẹn" +
            (first.Rate is { } rate ? $" và tỷ lệ lấp khung giờ {Percent(rate)}." : ".");
        return StaffTable(period, summary, [new("Xếp hạng chuyên khoa",
            ["Chuyên khoa", "Lịch hẹn", "Khung giờ", "Khung giờ đã đặt", "Tỷ lệ lấp"], rows)], query, NextStaffPage(page, ranking.Length));
    }

    private async Task<AiToolExecutionResult> CountNewPatientsAsync(StaffCopilotPeriod requested, string query, CancellationToken ct)
    {
        var today = _clock.VietnamToday;
        var previous = StaffCopilotPeriod.Phrase(query) switch
        {
            "thang nay" => StaffCopilotPeriod.Parse("thang truoc", today)!,
            "quy nay" => StaffCopilotPeriod.Parse("quy truoc", today)!,
            _ => PreviousPeriod(requested)
        };
        var comparison = StaffPeriodComparison.Build(requested, previous, today, StaffCopilotPeriod.Phrase(query));
        var currentCount = await CountCreatedPatientsAsync(comparison.Current, ct);
        var previousCount = await CountCreatedPatientsAsync(comparison.Previous, ct);
        var unknown = await _db.Patients.AsNoTracking().AnyAsync(p => p.CreatedAtUtc == null, ct);
        var label = comparison.IsPartial ? "cùng số ngày kỳ trước" : "kỳ trước";
        var summary = (currentCount == 0 ? "Không có hồ sơ bệnh nhân mới trong kỳ" :
            $"Có {NumberText(currentCount)} hồ sơ bệnh nhân mới trong kỳ") +
            $" · {label}: {NumberText(previousCount)} · {ChangeText(currentCount, previousCount)}." +
            (unknown ? " Một số hồ sơ cũ chưa ghi nhận ngày tạo." : "");
        return StaffTable(comparison.Current, summary,
            [new("Hồ sơ bệnh nhân mới", ["Chỉ số", comparison.CurrentLabel, comparison.PreviousLabel, "Chênh lệch", "Thay đổi (%)"],
                [RevenueComparisonRow("Hồ sơ mới", currentCount, previousCount, false)])]);
    }

    private Task<int> CountCreatedPatientsAsync(StaffCopilotPeriod period, CancellationToken ct)
    {
        var from = _clock.ConvertVietnamToUtc(period.From.ToDateTime(TimeOnly.MinValue));
        var to = _clock.ConvertVietnamToUtc(period.To.ToDateTime(TimeOnly.MaxValue));
        return _db.Patients.AsNoTracking().CountAsync(p => p.CreatedAtUtc >= from && p.CreatedAtUtc <= to, ct);
    }

    private sealed record DepartmentOccupancy(string Name, int Appointments, int Slots, int Filled)
    {
        public decimal? Rate => Slots == 0 ? null : 100m * Filled / Slots;
    }
}
