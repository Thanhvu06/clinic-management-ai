using System.Text.Json;
using ClinicManagement.Application.AI;
using System.Text.RegularExpressions;
using ClinicManagement.Application.AI.DTOs;
using ClinicManagement.Application.AI.Planning;
using ClinicManagement.Application.AI.Tools;
using ClinicManagement.Infrastructure.AI.Tools;

namespace ClinicManagement.Infrastructure.AI.Planning;

internal static partial class StaffCopilotFollowUp
{
    private static readonly JsonSerializerOptions RowJson = new(JsonSerializerDefaults.Web);
    private static readonly Regex RowReference = new(
        @"\b(?:lich(?: hen| kham)?|nguoi(?: benh)?|benh nhan|ca(?: kham)?|luot(?: kham)?|khoa|chuyen khoa|dong|bac si|don(?: nghi phep)?) " +
        @"(?<reference>dau tien|dau bang|thu (?:nhat|hai|ba|tu|nam|sau|bay|tam|chin|muoi|\d{1,2})|do|ay|nay|kia|vua xem)\b",
        RegexOptions.CultureInvariant);
    private static readonly string[] Ordinal = ["nhat", "hai", "ba", "tu", "nam", "sau", "bay", "tam", "chin", "muoi"];

    private static AiPlannerDecision? PlanRowReference(AiActorRole role, AiFollowUpState state, string text)
    {
        if (state.Codes.Count == 0 || !RowReference.IsMatch(text)) return null;
        // Specific clinical boundaries apply before resolving a reference from the conversation.
        if (role != AiActorRole.Doctor && Regex.IsMatch(text, @"\b(?:chan doan|don thuoc|toa thuoc|di ung|tien su|benh an|xet nghiem|sinh hieu)\b"))
            return StaffCopilotLookupRouting.Unsupported(role, "Nội dung lâm sàng nằm ngoài quyền tra cứu của vai trò này.");
        var reference = RowReference.Match(text).Groups["reference"].Value;
        var index = 0;
        if (reference.StartsWith("thu ", StringComparison.Ordinal))
        {
            var ordinal = reference[4..];
            index = int.TryParse(ordinal, out var position) ? position - 1 : Array.IndexOf(Ordinal, ordinal);
        }
        else if (reference is "do" or "ay" or "nay" or "kia" or "vua xem" && state.Codes.Count != 1)
            return StaffCopilotLookupRouting.Unsupported(role, "Danh sách vừa hiển thị có nhiều dòng. Bạn muốn xem dòng thứ mấy?");
        if (index < 0 || index >= state.Codes.Count)
            return StaffCopilotLookupRouting.Unsupported(role, "Không có dòng đó trong danh sách vừa hiển thị.");

        var code = state.Codes[index];
        return role switch
        {
            AiActorRole.Doctor => StaffCopilotLookupRouting.Read("doctor.case_reason", AiChatIntentTypes.PatientSummary, new { query = code }),
            AiActorRole.Receptionist => StaffCopilotLookupRouting.Read("reception.lookup_appointment", AiChatIntentTypes.ViewAppointments,
                new { appointmentCode = code }),
            _ => new AiPlannerDecision
            {
                PlannerMode = AiPlannerModes.Deterministic, Intent = AiChatIntentTypes.AdminMetrics,
                SubIntent = "StaffListReference", Confidence = 1m, Message = code
            }
        };
    }

    private static string[] RowReferences(AiActorRole role, IReadOnlyList<AiToolExecutionResult> results)
    {
        foreach (var result in results)
        {
            if (result.Data is StaffLookupCard card)
            {
                var table = role == AiActorRole.Admin ? card.Tables.FirstOrDefault(t => t.Rows.Count != 0) :
                    card.Tables.FirstOrDefault(t => t.Rows.Any(r => r.Reference is not null));
                if (table is null) continue;
                return role == AiActorRole.Admin
                    ? table.Rows.Take(20).Select(row => string.Join("\n", table.Columns.Zip(row.Cells, (column, cell) => $"{column}: {cell}"))).ToArray()
                    : table.Rows.Where(row => row.Reference is not null).Take(20).Select(row => row.Reference!).ToArray();
            }
            var property = (role, result.ResultType) switch
            {
                (AiActorRole.Doctor, "doctor_queue") => "visitCode",
                (AiActorRole.Doctor, "doctor_appointments_today") or (AiActorRole.Receptionist, "reception_appointments") => "appointmentCode",
                _ => null
            };
            if (property is null) continue;
            var data = JsonSerializer.SerializeToElement(result.Data, RowJson);
            if (data.ValueKind != JsonValueKind.Array) continue;
            return data.EnumerateArray().Take(20).Select(row =>
                row.TryGetProperty(property, out var value) ? value.GetString() : null).OfType<string>().ToArray();
        }
        return [];
    }
}
