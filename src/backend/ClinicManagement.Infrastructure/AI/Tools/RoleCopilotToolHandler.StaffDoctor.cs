using ClinicManagement.Application.AI.Tools;
using ClinicManagement.Domain.Enums;
using ClinicManagement.Infrastructure.AI.Planning;
using Microsoft.EntityFrameworkCore;

namespace ClinicManagement.Infrastructure.AI.Tools;

public sealed partial class RoleCopilotToolHandler
{
    private async Task<AiToolExecutionResult> ListDoctorCasesAsync(AiToolExecutionContext context, HashSet<long> facilities,
        StaffCopilotPeriod period, string query, bool countOnly, int page, CancellationToken ct)
    {
        var visits = DoctorVisits(context, facilities).Where(v => v.VisitDate >= period.From && v.VisitDate <= period.To);
        var appointments = DoctorAppointments(context, facilities).Where(a => a.AppointmentDate >= period.From && a.AppointmentDate <= period.To);
        var shift = StaffCopilotParameters.Shift(query);
        appointments = FilterStaffAppointmentShift(appointments, shift);
        if (shift is { } hours)
        {
            var start = new TimeOnly(hours.StartHour, 0);
            var endsAtMidnight = hours.EndHour == 24;
            var end = new TimeOnly(hours.EndHour % 24, 0);
            var localOffset = (int)_clock.VietnamTimeZone.GetUtcOffset(_clock.UtcNow).TotalHours;
            var startUtc = (hours.StartHour - localOffset + 24) % 24;
            var endUtc = (hours.EndHour - localOffset + 24) % 24;
            var wrapsUtcMidnight = startUtc > endUtc;
            visits = visits.Where(v => v.Appointment != null
                ? v.Appointment.StartTime >= start && (endsAtMidnight || v.Appointment.StartTime < end)
                : wrapsUtcMidnight
                    ? v.CheckedInAtUtc.Hour >= startUtc || v.CheckedInAtUtc.Hour < endUtc
                    : v.CheckedInAtUtc.Hour >= startUtc && v.CheckedInAtUtc.Hour < endUtc);
        }
        var cases = visits.Select(v => new
        {
            v.Id, IsVisit = true, Day = v.VisitDate, Start = v.Appointment == null ? (TimeOnly?)null : v.Appointment.StartTime,
            CheckIn = (DateTime?)v.CheckedInAtUtc, Code = v.ShortCode ?? v.VisitCode, Name = v.Patient.FullName,
            Birth = v.Patient.DateOfBirth, Reason = v.ChiefComplaint ?? (v.Appointment == null ? null : v.Appointment.Reason)
        }).Concat(appointments.Select(a => new
        {
            a.Id, IsVisit = false, Day = a.AppointmentDate, Start = (TimeOnly?)a.StartTime,
            CheckIn = (DateTime?)null, Code = a.ShortCode ?? a.AppointmentCode, Name = a.Patient.FullName,
            Birth = a.Patient.DateOfBirth, Reason = a.Reason
        }));
        var visitCounts = await visits.GroupBy(v => v.Status).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct);
        var appointmentCounts = await appointments.GroupBy(a => a.Status).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct);
        var counts = visitCounts.Select(g => (Label: CopilotDisplayText.DoctorStatus(g.Key.ToString()), g.Count))
            .Concat(appointmentCounts.Select(g => (Label: CopilotDisplayText.DoctorStatus(g.Key.ToString()), g.Count)))
            .GroupBy(x => x.Label).ToDictionary(g => g.Key, g => g.Sum(x => x.Count));
        var total = counts.Values.Sum();
        var noShows = counts.GetValueOrDefault("Vắng mặt");
        var summary = $"Tổng {NumberText(total)} ca · Vắng mặt {NumberText(noShows)}";
        foreach (var count in counts.Where(x => x.Key != "Vắng mặt").OrderByDescending(x => x.Value).ThenBy(x => x.Key))
            summary += $" · {count.Key} {NumberText(count.Value)}";
        if (countOnly) return StaffTable(period, summary, []);

        var items = await cases.OrderBy(x => x.Day)
            .ThenBy(x => x.Start ?? TimeOnly.MinValue).ThenBy(x => x.CheckIn).ThenBy(x => x.IsVisit).ThenBy(x => x.Id)
            .Skip(StaffOffset(page)).Take(StaffPageSize).ToListAsync(ct);
        var visitIds = items.Where(x => x.IsVisit).Select(x => x.Id).ToArray();
        var appointmentIds = items.Where(x => !x.IsVisit).Select(x => x.Id).ToArray();
        // SQL Server stores these distinct enums as strings. Keep their mapped types through materialization.
        var visitStates = await visits.Where(v => visitIds.Contains(v.Id)).ToDictionaryAsync(v => v.Id, v => v.Status, ct);
        var appointmentStates = await appointments.Where(a => appointmentIds.Contains(a.Id)).ToDictionaryAsync(a => a.Id, a => a.Status, ct);
        var rows = items.Select(x => new StaffLookupRow(
            [IsoDate(x.Day), x.Start.HasValue ? Time(x.Start.Value) : x.CheckIn.HasValue
                ? Time(TimeOnly.FromDateTime(_clock.ConvertUtcToVietnam(x.CheckIn.Value))) : "—",
                x.Code, x.Name, Age(x.Birth, x.Day) ?? "—", x.Reason ?? "—",
                x.IsVisit && visitStates.TryGetValue(x.Id, out var visitStatus) ? CopilotDisplayText.DoctorStatus(visitStatus.ToString()) :
                    !x.IsVisit && appointmentStates.TryGetValue(x.Id, out var appointmentStatus) ? CopilotDisplayText.DoctorStatus(appointmentStatus.ToString()) : "—"],
            [new("Mở bàn khám", ExaminationRoute(x.Id, x.IsVisit))]) { Reference = x.Code }).ToArray();
        return StaffTable(period, summary, [new("Ca khám", ["Ngày", "Giờ", "Mã", "Bệnh nhân", "Tuổi", "Lý do khám", "Trạng thái"], rows)],
            query, NextStaffPage(page, total));
    }

    private async Task<AiToolExecutionResult> FindDoctorHistoryAsync(AiToolExecutionContext context, HashSet<long> facilities,
        StaffCopilotPeriod period, string query, string patient, int page, CancellationToken ct)
    {
        var visits = DoctorVisits(context, facilities).Where(v => v.ConsultationStartedAtUtc.HasValue ||
            v.Status == VisitStatus.InConsultation || v.Status == VisitStatus.WaitingForDiagnostics ||
            v.Status == VisitStatus.ResultsReady || v.Status == VisitStatus.ConsultationCompleted ||
            v.Status == VisitStatus.Completed || v.Status == VisitStatus.InPharmacy || v.Status == VisitStatus.InBilling);
        var appointments = DoctorAppointments(context, facilities)
            .Where(a => a.Status == AppointmentStatus.Completed || a.Status == AppointmentStatus.InConsultation);
        var matches = await MatchStaffPatientsAsync(_db.Patients.AsNoTracking().Where(p => visits.Any(v => v.PatientId == p.Id) ||
            appointments.Any(a => a.PatientId == p.Id)), patient, ct);
        if (matches.Count != 1)
            return StaffPatientChoices(period, query, page, matches, isDoctor: true);
        var match = matches[0];
        visits = visits.Where(v => v.PatientId == match.Id);
        appointments = appointments.Where(a => a.PatientId == match.Id);
        if (!period.IsDefault)
        {
            visits = visits.Where(v => v.VisitDate >= period.From && v.VisitDate <= period.To);
            appointments = appointments.Where(a => a.AppointmentDate >= period.From && a.AppointmentDate <= period.To);
        }
        var history = visits.Select(v => new
        {
            v.Id, IsVisit = true, Day = v.VisitDate, Code = v.ShortCode ?? v.VisitCode,
            Diagnosis = v.VisitSummary != null && v.VisitSummary.Doctor.UserId == context.ActorId ? v.VisitSummary.Diagnosis : null
        }).Concat(appointments.Select(a => new
        {
            a.Id, IsVisit = false, Day = a.AppointmentDate, Code = a.ShortCode ?? a.AppointmentCode,
            Diagnosis = a.VisitSummary != null && a.VisitSummary.Doctor.UserId == context.ActorId ? a.VisitSummary.Diagnosis : null
        }));
        var total = await history.CountAsync(ct);
        var items = await history.OrderByDescending(x => x.Day).ThenByDescending(x => x.Id).ThenByDescending(x => x.IsVisit)
            .Skip(StaffOffset(page)).Take(StaffPageSize).ToListAsync(ct);
        var visitIds = items.Where(x => x.IsVisit).Select(x => x.Id).ToArray();
        var appointmentIds = items.Where(x => !x.IsVisit).Select(x => x.Id).ToArray();
        var prescriptions = await _db.Prescriptions.AsNoTracking()
            .Where(p => p.PatientId == match.Id && p.Doctor != null && p.Doctor.UserId == context.ActorId &&
                (p.PatientVisitId.HasValue && visitIds.Contains(p.PatientVisitId.Value) ||
                 !p.PatientVisitId.HasValue && p.AppointmentId.HasValue && appointmentIds.Contains(p.AppointmentId.Value)))
            .OrderBy(p => p.Id)
            .Select(p => new
            {
                p.PatientVisitId, p.AppointmentId, Code = p.ShortCode,
                p.Status, Medicines = p.Items.OrderBy(i => i.MedicineId).Select(i => i.Medicine == null ? "Thuốc" : i.Medicine.Name).ToList()
            }).ToListAsync(ct);
        var rows = items.Select(x =>
        {
            var drugs = prescriptions.Where(p => x.IsVisit ? p.PatientVisitId == x.Id : p.AppointmentId == x.Id)
                .Select(p => $"{p.Code ?? "Đơn thuốc"} ({CopilotDisplayText.Localize(p.Status.ToString())}) {string.Join(", ", p.Medicines)}".Trim());
            var text = string.Join(" · ", drugs);
            return new StaffLookupRow([IsoDate(x.Day), x.Code, x.Diagnosis ?? "Chưa ghi nhận", text.Length == 0 ? "Chưa có đơn" : text],
                [new("Xem chi tiết", ExaminationRoute(x.Id, x.IsVisit, "history"))]);
        }).ToArray();
        return StaffTable(period,
            $"{match.Name} ({match.Code}) · {NumberText(total)} lần khám với bạn" + (period.IsDefault ? " trong hồ sơ." : "."),
            [new("Các lần khám với bạn", ["Ngày", "Mã", "Chẩn đoán", "Đơn thuốc"], rows)], query, NextStaffPage(page, total));
    }

    private async Task<AiToolExecutionResult> SummarizeOpenCaseAsync(AiToolExecutionContext context, HashSet<long> facilities, string json, CancellationToken ct)
    {
        if (!TryGetExactlyOneLong(json, "appointmentId", "visitId", out var appointmentId, out var visitId))
            return AiToolExecutionResult.Failed("STAFF_CASE_REQUIRED", "Hãy mở ca khám được phân công để xem tóm tắt.");
        var isVisit = visitId.HasValue;
        var caseId = visitId ?? appointmentId!.Value;
        var visits = DoctorVisits(context, facilities);
        var appointments = DoctorAppointments(context, facilities);
        if (!isVisit)
        {
            var linkedId = await visits.Where(v => v.AppointmentId == caseId).Select(v => (long?)v.Id).SingleOrDefaultAsync(ct);
            if (linkedId.HasValue)
            {
                caseId = linkedId.Value;
                isVisit = true;
            }
            else if (await _db.PatientVisits.AsNoTracking().AnyAsync(v => v.AppointmentId == caseId, ct))
            {
                return await GetDoctorPatientSummaryAsync(context, json, ct);
            }
        }
        var current = isVisit
            ? await visits.Where(v => v.Id == caseId).Select(v => new
            {
                v.PatientId, Name = v.Patient.FullName, Birth = v.Patient.DateOfBirth, Day = v.VisitDate,
                Code = v.ShortCode ?? v.VisitCode, Reason = v.ChiefComplaint,
                Diagnosis = v.VisitSummary != null ? v.VisitSummary.Diagnosis : null,
                Summary = v.VisitSummary != null ? v.VisitSummary.Summary : null
            }).SingleOrDefaultAsync(ct)
            : await appointments.Where(a => a.Id == caseId).Select(a => new
            {
                a.PatientId, Name = a.Patient.FullName, Birth = a.Patient.DateOfBirth, Day = a.AppointmentDate,
                Code = a.ShortCode ?? a.AppointmentCode, Reason = a.Reason,
                Diagnosis = a.VisitSummary != null ? a.VisitSummary.Diagnosis : null,
                Summary = a.VisitSummary != null ? a.VisitSummary.Summary : null
            }).SingleOrDefaultAsync(ct);
        if (current is null)
            return AiToolExecutionResult.Failed("STAFF_CASE_NOT_FOUND", "Không tìm thấy ca đang mở trong phạm vi được phân công.");

        var allergies = await _db.PatientAllergies.AsNoTracking().Where(a => a.PatientId == current.PatientId)
            .OrderBy(a => a.AllergenName).ThenBy(a => a.Id).Select(a => new { a.AllergenName, a.ReactionDescription }).Take(StaffPageSize).ToListAsync(ct);
        var history = await _db.VisitSummaries.AsNoTracking()
            .Where(s => s.Doctor.UserId == context.ActorId &&
                (s.PatientVisitId.HasValue
                    ? visits.Any(v => v.Id == s.PatientVisitId && v.PatientId == current.PatientId && (v.VisitDate < current.Day || v.VisitDate == current.Day && isVisit && v.Id < caseId))
                    : appointments.Any(a => a.Id == s.AppointmentId && a.PatientId == current.PatientId && (a.AppointmentDate < current.Day || a.AppointmentDate == current.Day && !isVisit && a.Id < caseId))))
            .Select(s => new { Day = s.PatientVisit != null ? s.PatientVisit.VisitDate : s.Appointment!.AppointmentDate, s.Id, s.Diagnosis, s.Summary })
            .OrderByDescending(s => s.Day).ThenByDescending(s => s.Id).Take(3).ToListAsync(ct);
        var results = await _db.DiagnosticResults.AsNoTracking()
            .Where(r => r.DiagnosticOrderItem.DiagnosticOrder.PatientId == current.PatientId &&
                r.DiagnosticOrderItem.DiagnosticOrder.OrderingDoctor.UserId == context.ActorId &&
                r.DiagnosticOrderItem.DiagnosticOrder.Status != DiagnosticOrderStatus.Cancelled &&
                (r.DiagnosticOrderItem.DiagnosticOrder.PatientVisitId.HasValue
                    ? visits.Any(v => v.Id == r.DiagnosticOrderItem.DiagnosticOrder.PatientVisitId)
                    : appointments.Any(a => a.Id == r.DiagnosticOrderItem.DiagnosticOrder.AppointmentId)))
            .OrderByDescending(r => r.ResultedAtUtc).ThenByDescending(r => r.Id)
            .Select(r => new { r.ResultedAtUtc, Name = r.DiagnosticOrderItem.DiagnosticService.Name, r.ResultText, r.Conclusion })
            .Take(5).ToListAsync(ct);
        var period = new StaffCopilotPeriod(current.Day, current.Day);
        return StaffTable(period, $"{current.Name} ({current.Code}) · Tuổi {Age(current.Birth, current.Day) ?? "chưa ghi nhận"} · Lý do khám {current.Reason ?? "chưa ghi nhận"}.",
            [
                new("Bệnh án ca đang mở", ["Chẩn đoán", "Tóm tắt"],
                    [new([current.Diagnosis ?? "Chưa ghi nhận", string.IsNullOrWhiteSpace(current.Summary) ? "Chưa ghi nhận" : current.Summary])]),
                new("Dị ứng", ["Dị nguyên", "Phản ứng"], allergies.Select(a => new StaffLookupRow([a.AllergenName, a.ReactionDescription ?? "—"])).ToArray()),
                new("Tiền sử ghi nhận trong các lần khám với bạn", ["Ngày", "Chẩn đoán", "Tóm tắt"], history.Select(s => new StaffLookupRow([IsoDate(s.Day), s.Diagnosis ?? "—", s.Summary])).ToArray()),
                new("Kết quả cận lâm sàng mới nhất", ["Ngày", "Dịch vụ", "Kết quả", "Kết luận"], results.Select(r =>
                    new StaffLookupRow([IsoDate(DateOnly.FromDateTime(_clock.ConvertUtcToVietnam(r.ResultedAtUtc))), r.Name, r.ResultText, r.Conclusion ?? "—"])).ToArray())
            ],
            actions: [new("Mở bệnh án", ExaminationRoute(caseId, isVisit, "encounter")), new("Mở tiền sử", ExaminationRoute(caseId, isVisit, "history")),
                new("Mở cận lâm sàng", ExaminationRoute(caseId, isVisit, "diagnostics"))]);
    }

    private static string ExaminationRoute(long id, bool isVisit, string? tab = null) =>
        $"/doctor/{(isVisit ? "visits" : "appointments")}/{id}/examination" + (tab is null ? "" : $"?tab={tab}");

    private AiToolExecutionResult StaffPatientChoices(StaffCopilotPeriod period, string query, int page, List<StaffPatientMatch> matches, bool isDoctor)
    {
        var title = period.IsDefault ? isDoctor ? "Hồ sơ khám theo bệnh nhân" : "Tra lịch hẹn theo bệnh nhân" : null;
        if (matches.Count == 0) return StaffTable(period, "Không tìm thấy bệnh nhân phù hợp trong phạm vi được phân quyền.", [], title: title);
        var choices = matches.Skip(StaffOffset(page)).Take(StaffPageSize).Select(p =>
            new StaffLookupChoice(p.Name, $"{p.Code} · Năm sinh {p.BirthDate?.Year.ToString() ?? "chưa có"}",
                (isDoctor ? "Tìm bệnh nhân " : "Tìm lịch hẹn của bệnh nhân ") + p.Code +
                (period.IsDefault ? "" : $" từ {Date(period.From)} đến {Date(period.To)}"))).ToArray();
        return StaffTable(period, $"Tìm thấy {NumberText(matches.Count)} bệnh nhân phù hợp. Chọn theo mã bệnh nhân và năm sinh.",
            [], query, NextStaffPage(page, matches.Count), choices: choices, title: title);
    }
}
