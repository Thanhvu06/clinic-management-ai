using System.Text.RegularExpressions;
using ClinicManagement.Application.AI.DTOs;
using ClinicManagement.Infrastructure.AI.ChatBooking;
using ClinicManagement.Infrastructure.AI.Knowledge;

namespace ClinicManagement.Infrastructure.AI;

public partial class AiSpecialtyService
{
    private bool _knowledgeAttempted;

    private static readonly Regex ProcessTopic = new(
        @"\b(?:kham|bac si|benh nhan|le tan|phong mach|cliniccare|(?:doi|huy) lich|tai khoan|quy trinh dat lich|dat lich (?:online|truc tuyen|tren web)|" +
        @"lich hen|giay hen|gio trong|gio hen|doi hen|hen da chot|cho xac nhan|doi xac nhan|" +
        @"dang nhap|dang xuat|du lieu|can cuoc|chup phim|xe lan|xet nghiem|can lam sang|phieu|toa|don thuoc|" +
        @"hoa don|bien lai|bill|vien phi|thanh toan|thu ngan|dieu phoi|quay tiep nhan)\b");
    private static readonly Regex QuestionCue = new(
        @"\b(?:bao lau|bao gio|bao nhieu|khi nao|the nao|gi|nao|sao|co nen|bam dau|hoi dau|may|hay|co phai|co can|o dau|duoc chu)\b|" +
        @"\b(?:khong|ko|k|chua|ha|a|chu)(?: vay| nhi)?$");
    private static readonly Regex PersonalAction = new(
        @"\b(?:giup|gium|ho toi|cua (?:toi|minh|em|con|anh|chi)|cho (?:toi|minh|em) (?:xem|dat|huy|doi)|" +
        @"(?:toi|minh|em) (?:can|muon) (?:xem|dat|huy|doi)|(?:lh|hd|apt) ?\d+)\b");

    private static readonly Regex PersonalRecord = new(
        @"\b(?:(?:toi|minh|em|tui|anh|chi) (?:van |da |dang )?(?:con|co|nhan|no|duoc cap|duoc ke)|" +
        @"(?:ket qua|hoa don|phieu|lich hen|toa thuoc|don thuoc) (?:cua )?(?:toi|minh|em|tui)|" +
        @"(?:lan kham|buoi kham) (?:truoc|gan nhat)|(?:xem|tra cuu|mo|loc) (?:ho |cho )?(?:toi|minh|em|tui))\b");

    private bool IsUnresolved(AiChatResponseDto response) => response.DialogueOutcome switch
    {
        "UnclearInput" or "NothingToCancel" or "MedicinePriceNotFound" or "SemanticBooking" => true,
        "DoctorInformation" => response.Message.StartsWith("Mình không tìm thấy bác sĩ", StringComparison.Ordinal),
        "ClarificationRequired" => response.Message.StartsWith("Để chốt lịch khám", StringComparison.Ordinal),
        "PatientReadResolved" => !_currentUserService.UserId.HasValue &&
            response.Message.StartsWith("Vui lòng đăng nhập", StringComparison.Ordinal),
        null => response.Message == PatientFallbackMessage("Disabled"),
        _ => false
    };

    private async Task<AiChatResponseDto> RecoverProcessQuestionAsync(AiChatRequestDto request,
        AiChatResponseDto response, CancellationToken ct)
    {
        if (_knowledgeAttempted || _knowledgeAnswerer is null || response.Urgency != "ROUTINE" ||
            !IsUnresolved(response) || !IsFreshKnowledgeQuestion(request) || request.HasOpenBookingWizard ||
            request.DraftVersion.HasValue || response.BookingDraft is { SpecialtyId: not null } or { DraftId: not null } ||
            response.BookingDraft is not null && request.Context is { Count: > 0 } ||
            _chatBooking is not null || _chatBookingPaused is not null || _chatBookingOpened is not null)
            return response;

        if (response.DialogueOutcome == "DoctorInformation" &&
            PatientChatDoctorName.InformationName(request.Message) is { } name &&
            (PatientChatDoctorName.LooksLikeName(name) || !QuestionCue.IsMatch(KnowledgeText.Normalize(name))))
            return response;

        var question = ClinicQuestionNormalizer.Expand(request.Message);
        var text = KnowledgeText.Normalize(question);
        if (!ProcessTopic.IsMatch(text) || !question.Contains('?') && !QuestionCue.IsMatch(text) ||
            PersonalAction.IsMatch(text) && !ClinicKnowledgeGatePolicy.IsProcedureQuestion(question) || IsTargetedAppointmentCancellation(text) ||
            response.DialogueOutcome == "PatientReadResolved" && PersonalRecord.IsMatch(text) &&
                !ClinicKnowledgeGatePolicy.IsProcedureQuestion(question) ||
            _currentUserService.UserId.HasValue && IsOwnReadRequest(question) ||
            SemanticSafety.PatientSafetyScreen.SafetyNet(question) is not null ||
            ClinicKnowledgeGatePolicy.IsOutsideClinic(question) || KnowledgeQuestionPolicy.HasSymptoms(question) ||
            SymptomSpecialtyRules.HasSymptom(question) || KnowledgeQuestionPolicy.IsTreatmentDietQuestion(question) ||
            AiMedicalAdviceRequest.IsDiagnosisRequest(question) || AiMedicalAdviceRequest.IsPrescriptionOrDoseRequest(question) ||
            CascadeMedicationPolicy.IsUseQuestion(question) ||
            await PatientChatBookingStore.LoadVisibleAsync(_dbContext, request.SessionId, _currentUserService.UserId,
                _dateTimeProvider.UtcNow, request.Context, ct) is not null)
            return response;

        _knowledgeAttempted = true;
        var query = Regex.Replace(question, @"\b(?:bill|dc|đc|bs|pk)\b", m => m.Value.ToLowerInvariant() switch
        {
            "bill" => "hóa đơn", "bs" => "bác sĩ", "pk" => "phòng khám", _ => "được"
        }, RegexOptions.IgnoreCase);
        var answer = await _knowledgeAnswerer.AnswerAsync(query, ct);
        if (answer is null || answer.Sources.Count == 0 || answer.Sources.Any(s => s.DocId == "emergency") || string.IsNullOrWhiteSpace(answer.Text)) return response;
        return await KnowledgeResponseAsync(request, question, answer, ResolveDraftVersion(request.DraftVersion, false), ct);
    }
}
