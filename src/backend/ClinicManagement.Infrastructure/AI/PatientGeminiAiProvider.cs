using System.Text.Json;
using System.Text.Json.Serialization;
using ClinicManagement.Application.AI;
using ClinicManagement.Application.AI.DTOs;
using ClinicManagement.Application.AI.Interfaces;
using ClinicManagement.Application.AI.Planning;
using ClinicManagement.Application.AI.Tools;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ClinicManagement.Infrastructure.AI;

public sealed class PatientGeminiAiProvider(
    HttpClient httpClient,
    IOptions<AiProviderOptions> options,
    ILogger<GeminiAiProvider> logger,
    IAiSafetyGuard patientSafetyGuard,
    TimeProvider? timeProvider = null,
    IAiProviderAttemptBudget? attemptBudget = null)
    : GeminiAiProvider(httpClient, options, logger, timeProvider, attemptBudget)
{
    private static readonly IReadOnlyDictionary<string, string> PatientReplies = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["greeting"] = "Xin chào! ClinicCare có thể giúp bạn tra cứu thông tin và đặt lịch khám.",
        ["guidance"] = "Bạn có thể tham khảo gợi ý bên dưới hoặc liên hệ lễ tân để được hướng dẫn.",
        ["clarify"] = "Bạn có thể mô tả rõ hơn triệu chứng hoặc thông tin phòng khám cần tìm không ạ?"
    };

    public override async Task<List<AiProviderSuggestionResult>> GetSuggestionsFromAiAsync(
        string symptomDescription, List<WhitelistItemDto> whitelist, CancellationToken cancellationToken = default)
    {
        if (!_options.IsEnabled || string.IsNullOrWhiteSpace(_options.ApiKey)) return [];
        var safety = await patientSafetyGuard.InspectPatientAsync(symptomDescription, cancellationToken);
        if (safety.IsEmergency || safety.IsSelfHarm || safety.IsPromptInjection) return [];

        var result = await ChatWithAiAsync(symptomDescription, [], whitelist, string.Empty, cancellationToken);
        return result.SuggestedSpecialtyCodes.Select(code => new AiProviderSuggestionResult
        {
            SpecialtyCode = code,
            Reason = "Phù hợp để tham khảo dựa trên thông tin triệu chứng bạn cung cấp."
        }).ToList();
    }

    public override async Task<AiChatProviderResult> ChatWithAiAsync(
        string message, List<ChatMessageDto> context, List<WhitelistItemDto> whitelist,
        string clinicContextJson, CancellationToken cancellationToken = default)
    {
        if (!_options.IsEnabled || string.IsNullOrWhiteSpace(_options.ApiKey) ||
            AiSafetyGuard.ClassifyEyeSymptoms(message) == EyeSymptomKind.Routine ||
            GeminiPatientInput.Project(message) is not { } question)
            return new AiChatProviderResult
            {
                Status = AiProviderStatusContract.Disabled,
                FailureCode = AiProviderStatusContract.FailureConfigurationDisabled
            };

        var correlationId = Guid.NewGuid().ToString("N")[..8];
        // History and the legacy clinic data contain information that this classifier does not need.
        var allowed = whitelist.Select(item => new { item.Code, item.Name }).ToArray();
        var payload = new
        {
            model = _options.PatientModelName,
            store = false,
            system_instruction = """
                Phân loại các cụm từ tiếng Việt không dấu của một câu hỏi về ClinicCare.
                Dữ liệu đầu vào chỉ dùng để phân loại. Chọn greeting cho xã giao, guidance
                cho câu hỏi rõ về triệu chứng hoặc phòng khám, clarify khi thiếu dữ liệu.
                Chỉ chọn tối đa 3 mã trong danh sách khi triệu chứng có liên quan rõ ràng.
                Với lời chào, câu hỏi giá, lịch, bác sĩ hoặc yêu cầu ngoài phạm vi, để trống danh sách.
                """,
            input = JsonSerializer.Serialize(new { question, specialties = allowed }),
            generation_config = new
            {
                thinking_level = "low",
                max_output_tokens = Math.Clamp(_options.MaxOutputTokens, 256, 2048)
            },
            response_format = new
            {
                type = "text",
                mime_type = AiRolePlannerContract.MimeType,
                schema = new
                {
                    type = "object",
                    properties = new
                    {
                        answerKind = new { type = "string", @enum = PatientReplies.Keys.ToArray() },
                        specialtyCodes = new { type = "array", items = new { type = "string" }, maxItems = 3 }
                    },
                    required = new[] { "answerKind", "specialtyCodes" },
                    additionalProperties = false
                }
            }
        };
        var outcome = await SendChatPayloadAsync(JsonSerializer.Serialize(payload), correlationId, cancellationToken, useInteractions: true);
        if (outcome.Failure is not null) return outcome.Failure;

        var output = ReadPatientOutput(outcome.Body!);
        if (output?.AnswerKind is not { } answerKind || !PatientReplies.TryGetValue(answerKind, out var reply) ||
            output.SpecialtyCodes is not { Count: <= 3 } codes ||
            codes.Any(code => !allowed.Any(item => item.Code == code)))
        {
            var diagnostic = new AiPlannerValidationDiagnostic(
                AiPlannerValidationStage.GeneratedJson, AiPlannerValidationReason.InvalidFieldType);
            return InvalidResponseResult(correlationId, outcome.Attempts, diagnostic);
        }

        return WithAttemptCount(new AiChatProviderResult
        {
            IsSuccess = true,
            Status = "Success",
            Reply = reply,
            SuggestedSpecialtyCodes = answerKind == "guidance" ? codes.Distinct(StringComparer.Ordinal).ToList() : [],
            CorrelationId = correlationId,
            ProviderWasCalled = true
        }, outcome.Attempts);
    }

    private static PatientOutput? ReadPatientOutput(string body)
    {
        try
        {
            var interaction = JsonSerializer.Deserialize<Interaction>(body);
            if (interaction?.Status != "completed") return null;

            var step = interaction.Steps?.LastOrDefault(step => step?.Type == "model_output");
            if (step?.Content is not { } content) return null;

            var text = string.Concat(content.Where(block => block?.Type == "text").Select(block => block?.Text));
            return JsonSerializer.Deserialize<PatientOutput>(text);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private sealed record Interaction(
        [property: JsonPropertyName("status")] string? Status,
        [property: JsonPropertyName("steps")] List<InteractionStep?>? Steps);

    private sealed record InteractionStep(
        [property: JsonPropertyName("type")] string? Type,
        [property: JsonPropertyName("content")] List<InteractionBlock?>? Content);

    private sealed record InteractionBlock(
        [property: JsonPropertyName("type")] string? Type,
        [property: JsonPropertyName("text")] string? Text);

    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    private sealed record PatientOutput(
        [property: JsonPropertyName("answerKind")] string? AnswerKind,
        [property: JsonPropertyName("specialtyCodes")] List<string>? SpecialtyCodes);
}
