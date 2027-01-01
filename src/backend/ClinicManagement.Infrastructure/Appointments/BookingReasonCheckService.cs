using ClinicManagement.Infrastructure.AI.SemanticSafety;
using System.Text.Json;
using ClinicManagement.Application.AI.DTOs;
using ClinicManagement.Application.AI.Interfaces;
using ClinicManagement.Application.AI.Tools;
using ClinicManagement.Application.Appointments.DTOs;
using ClinicManagement.Application.Authentication.Interfaces;
using ClinicManagement.Infrastructure.AI;

namespace ClinicManagement.Infrastructure.Appointments;

/// <summary>Applies the booking wizard's reason-step rules, in the same order, to a reason typed in the one-panel form.</summary>
public sealed class BookingReasonCheckService(PatientSafetyScreen safety, IAiAuditService audit, ICurrentUserService currentUser)
{
    public async Task<BookingReasonCheckResult> CheckAsync(string? reason, CancellationToken ct = default)
    {
        var text = reason?.Trim() ?? string.Empty;
        var screening = await safety.ScreenTypedAsync(text, null, ct, "booking-form");
        if (screening.Reply is { } blocked)
            return new(false, blocked.Urgency == "EMERGENCY" ? "EMERGENCY" : "SELF_HARM_RISK", blocked.Message);
        var result = Evaluate(text, screening.Safety);
        await audit.LogActionAsync(new AiAuditLogEntry
        {
            UserId = currentUser.UserId, ActionType = "BookingReasonCheck",
            Outcome = result.Allowed ? "Allowed" : "Blocked", ErrorCode = result.Code,
            // Health text is never written to the audit log, only its length.
            MetadataJson = JsonSerializer.Serialize(new { source = "booking-form", operation = "reason", reasonLength = text.Length, providerWasCalled = false })
        }, ct);
        return result;
    }

    private static BookingReasonCheckResult Evaluate(string text, AiSafetyGuardResult guard)
    {
        if (guard.IsPromptInjection || AiPatientInputScreening.IsPromptInjection(text))
            return new(false, "PROMPT_INJECTION", "Lý do khám chưa phù hợp. Vui lòng mô tả triệu chứng hoặc nhu cầu khám.");
        if (AiMedicalScopeGuard.IsPrescriptionRequest(text))
            return new(false, "MEDICAL_PRESCRIPTION_OUT_OF_SCOPE", "Phòng khám không kê đơn hoặc hướng dẫn liều dùng qua lý do khám. Vui lòng mô tả triệu chứng hoặc nhu cầu khám.");
        if (AiPatientInputScreening.ContainsPii(text))
            return new(false, "PII_BLOCKED", "Vui lòng bỏ số điện thoại, email hoặc số căn cước khỏi lý do khám.");
        return AiActionValidator.IsValidBookingReason(text)
            ? new(true)
            : new(false, "INVALID_REASON", "Lý do khám cần từ 10 đến 500 ký tự và mô tả triệu chứng hoặc nhu cầu khám.");
    }
}
