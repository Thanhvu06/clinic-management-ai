using ClinicManagement.Application.AI;
using ClinicManagement.Application.AI.DTOs;
using ClinicManagement.Application.AI.Knowledge;
using ClinicManagement.Application.AI.Tools;
using ClinicManagement.Application.AI.Unanswered;
using ClinicManagement.Infrastructure.AI.Knowledge;
using Microsoft.EntityFrameworkCore;

namespace ClinicManagement.Infrastructure.AI;

public partial class AiSpecialtyService
{
    private const string PreparationUnavailableMessage =
        "Mình chưa có thông tin chắc chắn về phần chuẩn bị này. Bạn hỏi lễ tân hoặc nhân viên phòng khám trước ngày khám nhé.";

    private readonly IClinicKnowledgeAnswerer? _knowledgeAnswerer;
    private readonly Microsoft.Extensions.Options.IOptions<ClinicManagement.Application.Common.Expiry.ExpiryRulesOptions>? _expiryOptions;
    private readonly Microsoft.Extensions.Options.IOptions<Microsoft.AspNetCore.Identity.IdentityOptions>? _identityOptions;
    private readonly IAiProviderConfigurationInspector? _providerConfiguration;

    private async Task<AiChatResponseDto?> ResolveKnowledgeAsync(AiChatRequestDto request, string message,
        string intent, ClinicManagement.Application.AI.Interfaces.IntentClassificationResult classification, int version, CancellationToken ct, bool early = false)
    {
        if (early && await ResolveBookingPolicyAsync(request, message, version, ct) is { } policy) return policy;
        if (early && string.IsNullOrWhiteSpace(request.Intent) && _knowledgeAnswerer is not null &&
            VisitPreparationQuestionPolicy.IsVisitPreparationQuestion(message))
            return await ResolveVisitPreparationAsync(request, message, version, ct);
        var expanded = ClinicQuestionNormalizer.Expand(message);
        var fresh = IsFreshKnowledgeQuestion(request);
        if (ClinicKnowledgeGatePolicy.IsOutsideClinic(expanded) || !early && fresh && IsOwnReadRequest(message)) return null;
        if (early && fresh && ClinicKnowledgeGatePolicy.CanUseSemanticFallback(expanded) &&
            (!classification.IsClear || !string.Equals(expanded, message, StringComparison.Ordinal)) &&
            ClinicKnowledgeGatePolicy.InformationTopic(expanded) is { } topic && topic != ClinicInformationTopic.None)
            return await ResolveRecoveredClinicInformationAsync(request, expanded, topic, version, ct);

        var legacy = KnowledgeQuestionPolicy.IsCandidate(message, intent, !string.IsNullOrWhiteSpace(request.Intent), classification);
        var recover = fresh && ClinicKnowledgeGatePolicy.CanUseSemanticFallback(expanded) &&
            (!classification.IsClear || ClinicKnowledgeGatePolicy.IsInformationQuestion(expanded)) &&
            (intent != AiChatIntentTypes.StartBooking || ClinicKnowledgeGatePolicy.IsProcedureQuestion(expanded));
        var earlyGuidance = KnowledgeQuestionPolicy.IsEarlyGuidance(message, classification);
        if (_knowledgeAttempted || _knowledgeAnswerer is null || early != earlyGuidance || !legacy && !recover)
            return null;
        _knowledgeAttempted = legacy || recover && _knowledgeAnswerer is IClinicSemanticKnowledgeAnswerer;
        var answer = recover && _knowledgeAnswerer is IClinicSemanticKnowledgeAnswerer semantic
            ? await semantic.AnswerThroughIntentGateAsync(expanded, ct)
            : legacy ? await _knowledgeAnswerer.AnswerAsync(KnowledgeQuestionPolicy.WithPolicyWording(message), ct) : null;
        if (answer is null) return null;
        return await KnowledgeResponseAsync(request, message, answer, version, ct);
    }

    private async Task<AiChatResponseDto> KnowledgeResponseAsync(AiChatRequestDto request, string message,
        KnowledgeAnswer answer, int version, CancellationToken ct)
    {
        if (NoShowPolicyAnswer.Contradicts(answer.Text, NoShowRule, message))
            answer = new KnowledgeAnswer(NoShowPolicyAnswer.Compose(message, NoShowRule), [NoShowPolicyAnswer.Source], false, answer.ProviderWasCalled);
        var block = AiProviderOutputGuard.Inspect(AiActorRole.Patient, answer.Text);
        var response = new AiChatResponseDto
        {
            Message = block?.Message ?? answer.Text,
            DialogueOutcome = block?.Code ?? (answer.Generated ? "KnowledgeAnswer" : "KnowledgeExtractive"),
            Sources = block is null ? answer.Sources.ToList() : [],
            Urgency = block?.Emergency == true ? "EMERGENCY" : "ROUTINE",
            SafetyNotice = block?.Message,
            PrimaryIntent = AiChatIntentTypes.UnclearOrOutOfScope,
            ProviderWasCalled = false, ProviderAttemptCount = 0,
            ProviderStatus = ExternalProviderStatusWhenNotCalled(),
            LocalModelStatus = LocalModelStatusOf(answer),
            ProviderState = block is not null ? AiProviderStatusContract.SafetyBlocked : answer.Generated ? AiProviderStatusContract.LocalModel
                : answer.ProviderWasCalled ? "Degraded" : "NotCalled",
            ExecutionMode = block is not null ? AiProviderStatusContract.ExecutionManualHandoff : answer.Generated
                ? AiProviderStatusContract.ExecutionLocalModelAssisted : AiProviderStatusContract.ExecutionDeterministicFallback,
            FallbackActive = !answer.Generated || block is not null, ManualSelectionRequired = block is not null
        };
        if (block?.Emergency == true)
            response.Actions.Add(new AiActionDto { Id = "act-emergency-115", Type = AiActionTypes.CallEmergency,
                Label = "Gọi cấp cứu 115", Style = "danger", Payload = new AiActionPayloadDto { TargetUrl = "tel:115" } });
        // The existing protected hook already transports toolResults; this mirrors public citations without changing that hook.
        if (response.Sources.Count > 0)
            response.ToolResults.Add(new AiToolExecutionResult { ResultType = "knowledge_sources", Data = new { sources = response.Sources } });
        await PreserveExistingDraftAsync(request, response, ct);
        return WithDraftVersionSync(response, version);
    }

    // Knowledge turns never reach Gemini, so its status says only whether it was available.
    private string ExternalProviderStatusWhenNotCalled() =>
        _providerConfiguration?.GetSnapshot() is { } snapshot && !(snapshot.IsEnabled && snapshot.KeyConfigured)
            ? AiProviderStatusContract.Disabled
            : AiProviderStatusContract.NotCalled;

    private static string LocalModelStatusOf(KnowledgeAnswer answer) =>
        answer.Generated ? AiProviderStatusContract.LocalModelSuccess
        : answer.ProviderWasCalled ? AiProviderStatusContract.LocalModelFailed
        : AiProviderStatusContract.LocalModelNotCalled;

    private async Task<AiChatResponseDto> ResolveVisitPreparationAsync(
        AiChatRequestDto request, string message, int version, CancellationToken ct)
    {
        _knowledgeAttempted = true;
        var expanded = ClinicQuestionNormalizer.Expand(message);
        var answer = _knowledgeAnswerer is IClinicSemanticKnowledgeAnswerer semantic &&
                     ClinicKnowledgeGatePolicy.CanUseSemanticFallback(expanded)
            ? await semantic.AnswerThroughIntentGateAsync(expanded, ct)
            : await _knowledgeAnswerer!.AnswerAsync(expanded, ct);
        if (answer is not null && !VisitPreparationQuestionPolicy.GivesAdultFastingHoursToChild(message, answer))
            return await KnowledgeResponseAsync(request, message, answer, version, ct);

        return await VisitPreparationUnavailableResponseAsync(request, version, ct);
    }

    private async Task<AiChatResponseDto> VisitPreparationUnavailableResponseAsync(
        AiChatRequestDto request, int version, CancellationToken ct)
    {
        var phone = await _dbContext.Facilities.AsNoTracking()
            .Where(f => f.IsActive && f.Phone != null && f.Phone != "")
            .OrderBy(f => f.Id)
            .Select(f => f.Phone)
            .FirstOrDefaultAsync(ct);
        if (string.IsNullOrWhiteSpace(phone))
        {
            phone = await _dbContext.ClinicLocations.AsNoTracking()
                .Where(l => l.IsActive && l.Phone != null && l.Phone != "")
                .OrderBy(l => l.Id)
                .Select(l => l.Phone)
                .FirstOrDefaultAsync(ct);
        }

        var trimmedPhone = string.IsNullOrWhiteSpace(phone) ? null : phone.Trim();
        var text = trimmedPhone is not null
            ? $"{PreparationUnavailableMessage} Số điện thoại phòng khám: {trimmedPhone}."
            : PreparationUnavailableMessage;

        var response = new AiChatResponseDto
        {
            Message = text,
            Reply = text,
            DialogueOutcome = "UnclearInput",
            UnansweredReason = AiUnansweredReasons.MissingInfo,
            PrimaryIntent = AiChatIntentTypes.UnclearOrOutOfScope,
            Urgency = "ROUTINE",
            Sources = [],
            ProviderWasCalled = false,
            ProviderAttemptCount = 0,
            ProviderStatus = ExternalProviderStatusWhenNotCalled(),
            LocalModelStatus = AiProviderStatusContract.LocalModelNotCalled,
            ProviderState = AiProviderStatusContract.NotCalled,
            ExecutionMode = AiProviderStatusContract.ExecutionDeterministicFallback,
            FallbackActive = true
        };
        response.Actions.Add(await CreateContactReceptionActionAsync(ct));
        await PreserveExistingDraftAsync(request, response, ct);
        return WithDraftVersionSync(response, version);
    }

    private static bool IsFreshKnowledgeQuestion(AiChatRequestDto request) =>
        string.IsNullOrWhiteSpace(request.Intent) && string.IsNullOrWhiteSpace(request.ContextSnapshotId) &&
        string.IsNullOrWhiteSpace(request.DraftId) && string.IsNullOrWhiteSpace(request.PendingSlotDate) &&
        !request.PendingSpecialtyId.HasValue && !request.PendingDoctorId.HasValue && !request.PendingSlotId.HasValue &&
        string.IsNullOrWhiteSpace(request.Reason);
}
