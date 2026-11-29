using ClinicManagement.Application.AI.Tools;
using ClinicManagement.Domain.Entities;
using ClinicManagement.Domain.Enums;
using ClinicManagement.Infrastructure.AI.Planning;
using Microsoft.EntityFrameworkCore;

namespace ClinicManagement.Infrastructure.AI.Tools;

public sealed partial class RoleCopilotToolHandler
{
    private async Task<AiToolExecutionResult> SummarizeDoctorCaseByCodeAsync(AiToolExecutionContext context,
        HashSet<long> facilities, string code, CancellationToken ct)
    {
        var visits = DoctorVisits(context, facilities);
        var appointments = DoctorAppointments(context, facilities);
        var prefix = code.Length > 2 ? code[..2] : "";
        visits = prefix switch
        {
            "LK" => visits.Where(v => v.ShortCode == code),
            "LH" => visits.Where(v => v.Appointment != null && v.Appointment.ShortCode == code),
            "BN" => visits.Where(v => v.Patient.ShortCode == code),
            _ => visits.Where(_ => false)
        };
        appointments = prefix switch
        {
            "LH" => appointments.Where(a => a.ShortCode == code),
            "BN" => appointments.Where(a => a.Patient.ShortCode == code),
            _ => appointments.Where(_ => false)
        };

        var visit = await visits.OrderByDescending(v => v.VisitDate).ThenByDescending(v => v.CheckedInAtUtc)
            .ThenByDescending(v => v.Id).Select(v => new
            {
                v.Id, v.VisitDate, Code = v.ShortCode ?? v.VisitCode, Patient = v.Patient.FullName,
                Reason = v.ChiefComplaint ?? (v.Appointment == null ? null : v.Appointment.Reason), v.Status,
                v.VitalSigns, Diagnosis = v.VisitSummary == null ? null : v.VisitSummary.Diagnosis
            }).FirstOrDefaultAsync(ct);
        var appointment = prefix == "LK" || prefix == "LH" && visit is not null ? null :
            await appointments.OrderByDescending(a => a.AppointmentDate).ThenByDescending(a => a.StartTime)
                .ThenByDescending(a => a.Id).Select(a => new
                {
                    a.Id, a.AppointmentDate, Code = a.ShortCode ?? a.AppointmentCode, Patient = a.Patient.FullName,
                    a.Reason, a.Status, a.VitalSigns, Diagnosis = a.VisitSummary == null ? null : a.VisitSummary.Diagnosis
                }).FirstOrDefaultAsync(ct);
        if (visit is not null && (appointment is null || visit.VisitDate >= appointment.AppointmentDate))
            return await BuildDoctorCaseSummaryAsync(visit.Id, true, visit.VisitDate, visit.Code, visit.Patient, visit.Reason,
                visit.Status.ToString(), visit.Diagnosis, visit.VitalSigns, ct);
        if (appointment is not null)
            return await BuildDoctorCaseSummaryAsync(appointment.Id, false, appointment.AppointmentDate, appointment.Code,
                appointment.Patient, appointment.Reason, appointment.Status.ToString(), appointment.Diagnosis, appointment.VitalSigns, ct);
        return AiToolExecutionResult.Failed("STAFF_CASE_NOT_FOUND", "Không tìm thấy ca khám trong phạm vi được phân công.");
    }

    private async Task<AiToolExecutionResult> BuildDoctorCaseSummaryAsync(long id, bool isVisit, DateOnly date, string code,
        string patient, string? reason, string status, string? diagnosis, AppointmentVitalSigns? vitals, CancellationToken ct)
    {
        var orders = await _db.DiagnosticOrders.AsNoTracking()
            .Where(o => o.Status != DiagnosticOrderStatus.Cancelled &&
                (isVisit ? o.PatientVisitId == id : o.PatientVisitId == null && o.AppointmentId == id))
            .OrderByDescending(o => o.OrderedAtUtc).ThenByDescending(o => o.Id).Take(StaffPageSize)
            .Select(o => new { o.ClinicalIndication, o.Status, Services = o.Items.Select(i => i.DiagnosticService.Name).ToList() })
            .ToListAsync(ct);
        var prescriptions = await _db.Prescriptions.AsNoTracking()
            .Where(p => isVisit ? p.PatientVisitId == id : p.PatientVisitId == null && p.AppointmentId == id)
            .OrderByDescending(p => p.CreatedAt).ThenByDescending(p => p.Id).Take(StaffPageSize)
            .Select(p => new { p.ShortCode, p.Status, Medicines = p.Items.Select(i => i.Medicine == null ? "Thuốc" : i.Medicine.Name).ToList() })
            .ToListAsync(ct);

        return StaffTable(new(date, date), $"{patient} ({code})",
            [
                new("Ca khám", ["Lý do khám", "Trạng thái", "Chẩn đoán"],
                    [new([reason ?? "Chưa ghi nhận", CopilotDisplayText.DoctorStatus(status), diagnosis ?? "Chưa ghi nhận"])]),
                new("Sinh hiệu", ["Nhiệt độ", "Huyết áp", "Mạch", "Nhịp thở", "SpO₂"],
                    vitals is null ? [] : [new([
                        VitalText(vitals.Temperature, "°C"),
                        vitals.BloodPressureSystolic is { } systolic && vitals.BloodPressureDiastolic is { } diastolic
                            ? $"{systolic}/{diastolic} mmHg" : "—",
                        VitalText(vitals.HeartRate, "lần/phút"), VitalText(vitals.RespiratoryRate, "lần/phút"), VitalText(vitals.SpO2, "%")])]),
                new("Chỉ định", ["Dịch vụ", "Chỉ định lâm sàng", "Trạng thái"], orders.Select(o =>
                    new StaffLookupRow([string.Join(", ", o.Services), o.ClinicalIndication, CopilotDisplayText.Localize(o.Status.ToString())!])).ToArray()),
                new("Đơn thuốc", ["Mã đơn", "Thuốc", "Trạng thái"], prescriptions.Select(p =>
                    new StaffLookupRow([p.ShortCode ?? "—", string.Join(", ", p.Medicines), CopilotDisplayText.Localize(p.Status.ToString())!])).ToArray())
            ], actions: [new("Mở bệnh án", ExaminationRoute(id, isVisit, "encounter"))]);
    }

    private static string VitalText(decimal? value, string unit) =>
        value.HasValue ? $"{value.Value.ToString("0.#", Vietnamese)} {unit}" : "—";
}
