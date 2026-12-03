using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using ClinicManagement.Application.AI.DTOs;
using ClinicManagement.Application.AI.Planning;
using ClinicManagement.Application.AI.Tools;

namespace ClinicManagement.Infrastructure.AI;

public partial class AiSpecialtyService
{
    private static readonly JsonSerializerOptions FollowUpJson = new(JsonSerializerDefaults.Web);

    private static readonly (string Type, string Subject, PatientRead Read)[] PatientRecordTopics =
    [
        ("patient_prescriptions", @"(?:don thuoc|toa thuoc|don|toa)",
            new("patient.get_my_prescriptions", AiActionTypes.ViewPrescriptions, SafeRoutes.Prescriptions, "đơn thuốc", AiChatIntentTypes.PrescriptionLookup)),
        ("patient_bills", @"(?:hoa don|bien lai)",
            new("patient.get_my_bills", AiActionTypes.ViewBills, SafeRoutes.Invoices, "hóa đơn", AiChatIntentTypes.ViewAppointments)),
        ("patient_diagnostic_results", @"(?:ket qua(?: can lam sang| xet nghiem)?|xet nghiem|chi dinh)",
            new("patient.get_my_diagnostic_results", AiActionTypes.ViewDiagnosticResults, SafeRoutes.DiagnosticResults,
                "kết quả cận lâm sàng", AiChatIntentTypes.DiagnosticLookup))
    ];

    private async Task<AiChatResponseDto?> ResolvePatientRecordReferenceAsync(AiChatRequestDto request,
        AiFollowUpState state, string text, int version, CancellationToken ct)
    {
        var topic = PatientRecordTopics.FirstOrDefault(t => t.Type == state.Topic);
        if (topic.Read is null || state.Codes.Count == 0 ||
            !Regex.IsMatch(text, $@"\b{topic.Subject} (?:do|nay|ay|kia|vua xem|vua roi|dau tien)\b"))
            return null;

        if (!long.TryParse(state.Codes[0], CultureInfo.InvariantCulture, out var id)) return null;
        var response = await RunPatientReadAsync(request, topic.Read, JsonSerializer.Serialize(new { recordId = id }), false, version, ct);
        response.DialogueOutcome = "FollowUpPatientRecordResolved";
        return response;
    }

    private static AiFollowUpState? PatientRecordFollowUp(AiChatResponseDto response, string anchor)
    {
        foreach (var result in response.ToolResults)
        {
            if (result.Status != "completed" || !PatientRecordTopics.Any(t => t.Type == result.ResultType)) continue;
            var data = JsonSerializer.SerializeToElement(result.Data, FollowUpJson);
            if (data.ValueKind != JsonValueKind.Array) continue;
            var ids = data.EnumerateArray().Take(MaxRememberedCodes)
                .Where(item => item.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.Number)
                .Select(item => item.GetProperty("id").GetInt64().ToString(CultureInfo.InvariantCulture)).ToArray();
            if (ids.Length != 0) return new AiFollowUpState { Topic = result.ResultType!, Codes = ids, Anchor = anchor };
        }
        return null;
    }
}
