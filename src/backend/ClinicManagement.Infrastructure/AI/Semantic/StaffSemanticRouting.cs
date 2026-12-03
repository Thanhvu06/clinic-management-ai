using System.Text.RegularExpressions;
using ClinicManagement.Application.AI;
using ClinicManagement.Application.AI.Conversation;
using ClinicManagement.Application.AI.DTOs;
using ClinicManagement.Application.AI.Planning;
using ClinicManagement.Application.AI.Tools;
using ClinicManagement.Infrastructure.AI.Knowledge;
using ClinicManagement.Infrastructure.AI.Planning;
using ClinicManagement.Infrastructure.Common;

namespace ClinicManagement.Infrastructure.AI.Semantic;

internal static class StaffSemanticRouting
{
    internal static async Task<AiPlannerDecision?> TryPlanAsync(ClinicSemanticRouter router, IAiDeterministicPlanner planner,
        AiCopilotPlanningContext context, AiPlannerDecision original, string? message, IReadOnlyList<AiToolDefinition> tools, CancellationToken ct)
    {
        if (!StaffCopilotLookupRouting.Applies(context.Role) ||
            !original.RequiresProvider && !(original.SubIntent == "StaffLookupUnsupported" &&
                original.Message?.StartsWith("Trợ lý chưa hỗ trợ nội dung này.", StringComparison.Ordinal) == true) ||
            NoShowPolicyAnswer.IsLockQuestion(message ?? "")) return null;

        var match = await router.MatchAsync(message, context.Role, ct);
        if (match?.OutsideRole == true)
            return StaffCopilotLookupRouting.Unsupported(context.Role, "Dữ liệu được hỏi nằm ngoài quyền tra cứu của vai trò này.");
        if (match?.OutsideDomain == true && !Regex.IsMatch(context.NormalizedMessage,
                @"\b(?:kham|benh|thuoc|y te|bac si|trieu chung|co so|lich|doanh thu|thanh toan|ca|khoa)\b"))
            return StaffCopilotLookupRouting.Unsupported(context.Role, "Câu hỏi này nằm ngoài phạm vi hỗ trợ của trợ lý ClinicCare.");
        if (match?.Route is not { } route) return null;
        var definition = tools.FirstOrDefault(t => t.Name == route.Name && t.Confirmation == AiToolConfirmationRequirement.None &&
            t.RiskLevel == AiToolRiskLevel.Low);
        if (definition is null) return null;

        var text = AiTextNormalizer.NormalizeForComparison(context.NormalizedMessage);
        var caseCode = Regex.Match(text, @"\b(?:lh|lk|bn)\s*\d+\b");
        var intents = context.Role switch
        {
            AiActorRole.Admin => AiChatIntentTypes.AdminMetrics,
            AiActorRole.Doctor => AiChatIntentTypes.PatientSummary,
            _ => AiChatIntentTypes.ViewAppointments
        };

        if (route.Name == "doctor.summarize_open_case" || definition.ResourceBinding.RequiresCurrentResource)
        {
            var alias = route.Name switch
            {
                "doctor.get_diagnostic_orders" => "chỉ định xét nghiệm",
                "doctor.get_prescription_status" => "trạng thái đơn thuốc",
                "doctor.summarize_open_case" => "tóm tắt ca đang mở",
                _ => "tóm tắt bệnh nhân"
            };
            return planner.Plan(new AiCopilotPlanningContext
            {
                Role = context.Role, Resource = context.Resource, CurrentTurnResource = context.CurrentTurnResource,
                Memory = context.Memory, Analysis = context.Analysis, NormalizedMessage = alias
            });
        }

        if (route.Name == "reception.lookup_appointment")
            return caseCode.Success && caseCode.Value.StartsWith("lh", StringComparison.Ordinal) ?
                StaffCopilotLookupRouting.Read(route.Name, intents, new { appointmentCode = DisplayCodeSearch.Canonical(caseCode.Value) }) : null;
        if (route.Name is "doctor.case_reason" or "doctor.summarize_case_by_code")
            return caseCode.Success ? StaffCopilotLookupRouting.Read(route.Name, intents, new { query = DisplayCodeSearch.Canonical(caseCode.Value) }) : null;
        if (route.Name is "admin.get_revenue_report" or "admin.get_revenue_summary")
            return AdminRevenuePeriod.TryParseQuestion(text, out var period)
                ? StaffCopilotLookupRouting.Read(route.Name, intents, new { period }) : null;
        if (route.Name == "admin.compare_revenue" && !Regex.IsMatch(text, @"\b(?:voi|so voi)\b")) return null;

        if (definition.ArgumentSchema.Any(a => a.Name == "patient"))
        {
            var subject = Regex.Match(StaffCopilotPeriod.WithoutDates(text).TrimEnd(' ', '.', '?', '!'),
                @"\b(?:benh nhan|nguoi benh)\s+(?<name>[^,.!?]+?)(?=\s+(?:co|ky|di ung|tung|da|phan ung)\b|$)");
            var patient = subject.Success ? subject.Groups["name"].Value : caseCode.Success && caseCode.Value.StartsWith("bn", StringComparison.Ordinal)
                ? DisplayCodeSearch.Canonical(caseCode.Value) : null;
            return patient is null ? null : StaffCopilotLookupRouting.Read(route.Name, intents, new { query = text, patient });
        }

        if (definition.ArgumentSchema.Count == 0) return StaffCopilotLookupRouting.Read(route.Name, intents, new { });
        if (definition.ArgumentSchema.Any(a => a.Name == "query"))
            return route.Name switch
            {
                "reception.list_appointments_by_date" or "doctor.list_cases_by_date" => StaffCopilotLookupRouting.Read(route.Name, intents,
                    new { query = text, countOnly = Regex.IsMatch(text, @"\b(?:bao nhieu|so luong|dem)\b") }),
                "admin.revenue_by_department" => StaffCopilotLookupRouting.Read(route.Name, intents, new { query = text, byDepartment = true }),
                _ => StaffCopilotLookupRouting.Read(route.Name, intents, new { query = text })
            };
        return null;
    }
}
