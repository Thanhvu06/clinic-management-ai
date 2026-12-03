using ClinicManagement.Application.AI.Tools;
using ClinicManagement.Domain.Enums;
using ClinicManagement.Infrastructure.AI.Planning;
using Microsoft.EntityFrameworkCore;

namespace ClinicManagement.Infrastructure.AI.Tools;

public sealed partial class RoleCopilotToolHandler
{
    private async Task<AiToolExecutionResult> GetDoctorCaseReasonAsync(AiToolExecutionContext context,
        HashSet<long> facilities, string query, CancellationToken ct)
    {
        var code = query.ToUpperInvariant();
        var visit = await DoctorVisits(context, facilities)
            .Where(v => v.ShortCode == code || v.VisitCode.ToUpper() == code ||
                v.Appointment != null && (v.Appointment.ShortCode == code || v.Appointment.AppointmentCode.ToUpper() == code))
            .Select(v => new DoctorCaseReason(v.Id, true, v.VisitDate, v.ShortCode ?? v.VisitCode, v.Patient.FullName,
                v.ChiefComplaint ?? (v.Appointment == null ? null : v.Appointment.Reason),
                v.VisitSummary != null && v.VisitSummary.Doctor.UserId == context.ActorId ? v.VisitSummary.Diagnosis : null))
            .FirstOrDefaultAsync(ct);
        var selected = visit ?? await DoctorAppointments(context, facilities)
            .Where(a => a.ShortCode == code || a.AppointmentCode.ToUpper() == code)
            .Select(a => new DoctorCaseReason(a.Id, false, a.AppointmentDate, a.ShortCode ?? a.AppointmentCode, a.Patient.FullName, a.Reason,
                a.VisitSummary != null && a.VisitSummary.Doctor.UserId == context.ActorId ? a.VisitSummary.Diagnosis : null))
            .FirstOrDefaultAsync(ct);
        if (selected is null)
            return AiToolExecutionResult.Failed("STAFF_CASE_NOT_FOUND", "Không tìm thấy ca khám trong phạm vi được phân công.");
        var reason = selected.Reason ?? "Chưa ghi nhận";
        var diagnosis = selected.Diagnosis ?? "Chưa ghi nhận";
        return StaffTable(new(selected.Day, selected.Day),
            $"{selected.Patient} ({selected.Code}) · Lý do khám: {reason}. Chẩn đoán: {diagnosis}.",
            [], actions: [new("Mở bàn khám", ExaminationRoute(selected.Id, selected.IsVisit))]);
    }

    private async Task<AiToolExecutionResult> GetDoctorPatientAllergiesAsync(AiToolExecutionContext context,
        HashSet<long> facilities, string patient, CancellationToken ct)
    {
        var visits = DoctorVisits(context, facilities);
        var appointments = DoctorAppointments(context, facilities)
            .Where(a => a.Status != AppointmentStatus.Cancelled && a.Status != AppointmentStatus.NoShow);
        var scopedPatients = _db.Patients.AsNoTracking().Where(p =>
            visits.Any(v => v.PatientId == p.Id) || appointments.Any(a => a.PatientId == p.Id));
        var matches = await MatchStaffPatientsAsync(scopedPatients, patient, ct);
        var period = new StaffCopilotPeriod(_clock.VietnamToday, _clock.VietnamToday);
        if (matches.Count == 0)
            return AiToolExecutionResult.Failed("STAFF_PATIENT_NOT_FOUND", "Không tìm thấy bệnh nhân trong phạm vi được phân công.");
        if (matches.Count > 1)
            return StaffTable(period, "Có nhiều bệnh nhân trùng tên. Hãy hỏi lại với mã bệnh nhân để chọn đúng hồ sơ.", []);

        var match = matches[0];
        var allergies = await _db.PatientAllergies.AsNoTracking()
            .Where(a => a.PatientId == match.Id && scopedPatients.Any(p => p.Id == a.PatientId) && a.AllergenType == AllergenType.Drug)
            .OrderBy(a => a.AllergenName).ThenBy(a => a.Id)
            .Select(a => new { a.AllergenName, a.ReactionDescription }).ToListAsync(ct);
        if (allergies.Count == 0)
            return StaffTable(period, $"{match.Name}: Chưa ghi nhận dị ứng thuốc.", []);
        var rows = allergies.Select(a => new StaffLookupRow([a.AllergenName, a.ReactionDescription ?? "Chưa ghi nhận"])).ToArray();
        return StaffTable(period, $"{match.Name}: Dị ứng thuốc đã ghi nhận gồm {string.Join(", ", allergies.Select(a => a.AllergenName))}.",
            [new("Dị ứng thuốc", ["Thuốc", "Phản ứng đã ghi nhận"], rows)]);
    }

    private sealed record DoctorCaseReason(long Id, bool IsVisit, DateOnly Day, string Code, string Patient, string? Reason, string? Diagnosis);
}
