using System.Text.RegularExpressions;
using ClinicManagement.Application.AI.Conversation;
using ClinicManagement.Application.AI.DTOs;
using ClinicManagement.Application.AI.Interfaces;
using ClinicManagement.Application.AI.Tools;
using ClinicManagement.Application.AI.Unanswered;
using ClinicManagement.Infrastructure.AI.Knowledge;
using ClinicManagement.Infrastructure.AI.Semantic;
using ClinicManagement.Infrastructure.AI.Tools;
using Microsoft.EntityFrameworkCore;

namespace ClinicManagement.Infrastructure.AI;

public partial class AiSpecialtyService
{
    private readonly ClinicSemanticRouter? _semanticRouter;

    private async Task<AiChatResponseDto?> ResolvePatientIntentFallbackAsync(AiChatRequestDto request, string message,
        IntentClassificationResult classification, string intent, int version, CancellationToken ct)
    {
        if (!AcceptsFollowUp(request) || !string.IsNullOrWhiteSpace(request.DraftId) ||
            NoShowPolicyAnswer.IsLockQuestion(message)) return null;
        var text = AiTextNormalizer.NormalizeForComparison(message);
        if (_semanticRouter is null || classification.IsClear && intent != AiChatIntentTypes.UnclearOrOutOfScope ||
            SymptomSpecialtyRules.HasSymptom(message) || SymptomSpecialtyRules.HasNamedSpecialty(message)) return null;
        var match = await _semanticRouter.MatchAsync(message, AiActorRole.Patient, ct);
        if (match?.OutsideRole == true)
        {
            var response = SemanticResponse("SemanticRoleDenied", AiChatIntentTypes.UnclearOrOutOfScope);
            response.Message = response.Reply = "Tài khoản bệnh nhân chỉ xem được dữ liệu của chính mình và thông tin công khai của phòng khám.";
            return WithDraftVersionSync(response, version);
        }
        if (match?.OutsideDomain == true && !HasClinicalVocabulary(message))
        {
            var response = SemanticResponse("SemanticOutOfScope", AiChatIntentTypes.UnclearOrOutOfScope);
            response.UnansweredReason = AiUnansweredReasons.OutOfScope;
            await ApplyOutOfScopeAsync(response, message, ct, semantic: true);
            return WithDraftVersionSync(response, version);
        }

        var route = match?.Route?.Name;
        if (route?.StartsWith("SP", StringComparison.Ordinal) == true)
            return await ResolveSemanticSpecialtyAsync(route, version, ct);
        var record = PatientRecordTopics.FirstOrDefault(topic => topic.Read.Tool == route).Read;
        if (record is not null)
        {
            var filters = PatientReadFilters.FromText(text, record.Tool, _dateTimeProvider.VietnamToday, out var invalidDate);
            return await RunPatientReadAsync(request, record, filters.ArgumentsJson(), invalidDate, version, ct);
        }

        return route switch
        {
            "patient.get_my_appointments" => await HandleViewAppointmentsAsync(request, version, ct),
            "clinic.pricing" => await HandlePricingInquiryAsync(request, message, version, ct),
            "clinic.information" => await HandleFacilityInquiryAsync(request, message, version, ct),
            "patient.reschedule" => await ResolveAppointmentChangeAsync(request, text, "reschedule", version, ct),
            "patient.cancel" => await ResolveAppointmentChangeAsync(request, text, "cancel", version, ct),
            "patient.book" => SemanticBooking(version),
            _ => null
        };
    }

    private static bool HasClinicalVocabulary(string message) => KnowledgeQuestionPolicy.HasSymptoms(message) ||
        Regex.IsMatch(AiTextNormalizer.NormalizeForComparison(message),
            @"\b(?:kham|benh|thuoc|trieu chung|bac si|y te|phong kham|dieu tri|xet nghiem|suc khoe|met|sot|chong mat|hoa don|lich hen)\b");

    private static AiChatResponseDto SemanticResponse(string outcome, string intent = AiChatIntentTypes.SpecialtyRecommendation) => new()
    {
        PrimaryIntent = intent, DialogueOutcome = outcome, AssistantStatus = "Online", ProviderStatus = "NotCalled",
        ProviderState = "NotCalled", Urgency = "ROUTINE", PromptVersion = GeminiAiProvider.CurrentPromptVersion
    };

    private static AiChatResponseDto SemanticBooking(int version)
    {
        var response = SemanticResponse("SemanticBooking", AiChatIntentTypes.StartBooking);
        response.Message = response.Reply = "Bạn có thể mở quy trình đặt lịch để chọn chuyên khoa, bác sĩ và giờ khám.";
        response.Actions.Add(new AiActionDto
        {
            Id = "act-semantic-booking", Type = AiActionTypes.StartBooking, Label = "Đặt lịch khám",
            Payload = new AiActionPayloadDto { TargetUrl = SafeRoutes.BookAppointment }
        });
        return WithDraftVersionSync(response, version);
    }

    private async Task<AiChatResponseDto?> ResolveSemanticSpecialtyAsync(string code, int version, CancellationToken ct)
    {
        var specialty = await _dbContext.Specialties.AsNoTracking()
            .Where(s => s.SpecialtyCode == code && s.IsActive && s.AiEnabled)
            .Select(s => new { s.Id, s.SpecialtyCode, s.Name }).SingleOrDefaultAsync(ct);
        if (specialty is null) return null;
        var response = SemanticResponse("SemanticSpecialtyResolved");
        response.Message = response.Reply = $"Bạn có thể khám chuyên khoa {specialty.Name} để được bác sĩ đánh giá triệu chứng.";
        response.SpecialtySuggestions.Add(new AiSpecialtySuggestionDto
        {
            SpecialtyId = specialty.Id, SpecialtyCode = specialty.SpecialtyCode, SpecialtyName = specialty.Name, Rank = 1,
            Reason = "Gợi ý chuyên khoa dựa trên triệu chứng bạn mô tả."
        });
        response.Actions.Add(new AiActionDto
        {
            Id = "act-semantic-specialty", Type = AiActionTypes.StartBooking, Label = $"Đặt lịch {specialty.Name}",
            Payload = new AiActionPayloadDto
            {
                SpecialtyId = specialty.Id, SpecialtyCode = specialty.SpecialtyCode, SpecialtyName = specialty.Name,
                TargetUrl = $"{SafeRoutes.BookAppointment}?specialtyId={specialty.Id}"
            }
        });
        return WithDraftVersionSync(response, version);
    }

    private static AiChatResponseDto WithDraftVersionSync(AiChatResponseDto response, int nextVersion)
    {
        if (response.BookingDraft != null)
        {
            response.BookingDraft.Version = nextVersion;
        }

        foreach (var action in response.Actions)
        {
            if (AiActionTypes.IsBookingAction(action.Type))
            {
                action.DraftVersion = nextVersion;
                if (action.Payload != null)
                {
                    action.Payload.DraftVersion = nextVersion;
                }
            }
        }

        return response;
    }
}
