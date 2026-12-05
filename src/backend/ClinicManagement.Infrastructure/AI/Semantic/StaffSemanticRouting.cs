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
        if (!StaffCopilotLookupRouting.Applies(context.Role) || NoShowPolicyAnswer.IsLockQuestion(message ?? "")) return null;

        var text = AiTextNormalizer.NormalizeForComparison(context.NormalizedMessage);
        var canFallback = CanUseSemanticFallback(original, text);
        var canReview = !canFallback && context.Memory?.FollowUp is null && CanReviewRead(original, text);
        if (!canFallback && !canReview) return null;

        var match = await router.MatchAsync(message, context.Role, ct, rawOnly: canReview);
        if (canReview && (match is not { Route: not null, OutsideRole: false, Score: >= 0.39, Separation: >= 0.10 } ||
            match.Route.Name is "clinic.search_knowledge" || match.Route.Name == original.ToolCalls[0].Name))
            return null;
        if (match?.OutsideRole == true)
            return StaffCopilotLookupRouting.Unsupported(context.Role, "Dữ liệu được hỏi nằm ngoài quyền tra cứu của vai trò này.");
        if (match?.OutsideDomain == true && !Regex.IsMatch(context.NormalizedMessage,
                @"\b(?:kham|benh|thuoc|y te|bac si|trieu chung|co so|lich|doanh thu|thanh toan|ca|khoa)\b"))
            return StaffCopilotLookupRouting.Unsupported(context.Role, "Câu hỏi này nằm ngoài phạm vi hỗ trợ của trợ lý ClinicCare.");
        if (match?.Route is not { } route) return null;
        var definition = tools.FirstOrDefault(t => t.Name == route.Name && t.Confirmation == AiToolConfirmationRequirement.None &&
            t.RiskLevel == AiToolRiskLevel.Low);
        if (definition is null) return null;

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
        if (route.Name == "admin.compare_revenue" && StaffCopilotParameters.RevenuePeriods(text) is null) return null;

        if (route.Name == "doctor.patient_allergies")
            return StaffCopilotAllergySubject.Find(text, requireAllergyCue: false) is { } allergyPatient
                ? StaffCopilotLookupRouting.Read(route.Name, intents, new { query = text, patient = allergyPatient })
                : null;

        if (definition.ArgumentSchema.Any(a => a.Name == "patient"))
        {
            var subject = StaffCopilotPeriod.WithoutDates(text).TrimEnd(' ', '.', '?', '!');
            var patient = caseCode.Success && caseCode.Value.StartsWith("bn", StringComparison.Ordinal)
                ? DisplayCodeSearch.Canonical(caseCode.Value) : FindNamedPatient(subject);
            return patient is null ? null : StaffCopilotLookupRouting.Read(route.Name, intents, new { query = text, patient });
        }

        if (definition.ArgumentSchema.Count == 0) return StaffCopilotLookupRouting.Read(route.Name, intents, new { });
        if (definition.ArgumentSchema.Any(a => a.Name == "query"))
            return route.Name switch
            {
                "reception.list_appointments_by_date" => StaffCopilotLookupRouting.Read(route.Name, intents,
                    new { query = text, countOnly = StaffCopilotParameters.IsCount(text), rank = StaffCopilotParameters.IsRanking(text) }),
                "doctor.list_cases_by_date" => StaffCopilotLookupRouting.Read(route.Name, intents,
                    new { query = text, countOnly = StaffCopilotParameters.IsCount(text) }),
                "admin.count_appointments" => StaffCopilotLookupRouting.Read(route.Name, intents,
                    new { query = text, rank = StaffCopilotParameters.IsRanking(text) }),
                "admin.revenue_by_department" => StaffCopilotLookupRouting.Read(route.Name, intents, new { query = text, byDepartment = true }),
                _ => StaffCopilotLookupRouting.Read(route.Name, intents, new { query = text })
            };
        return null;
    }

    private static bool CanUseSemanticFallback(AiPlannerDecision original, string text) =>
        original.RequiresProvider || original.SubIntent is "MissingAssignedCase" or "MissingAppointmentCode" or "AmbiguousCatalogQuery" ||
        original.SubIntent == "StaffLookupUnsupported" &&
        original.Message?.StartsWith("Trợ lý chưa hỗ trợ nội dung này.", StringComparison.Ordinal) == true ||
        original.SubIntent == "ClinicKnowledge" && !Regex.IsMatch(text,
            @"\b(?:gia|chi phi|dia chi|lien he|gio lam viec|huong dan|cong khai|cong bo|niem yet|website|danh muc)\b",
            RegexOptions.CultureInvariant);

    private static bool CanReviewRead(AiPlannerDecision original, string text) => original.ToolCalls switch
    {
        [{ Name: "doctor.list_cases_by_date" }] => StaffCopilotParameters.Shift(text) is null,
        [{ Name: "reception.list_appointments_by_date" }] => !StaffCopilotParameters.HasReceptionFilters(text),
        [{ Name: "admin.revenue_by_department" }] => !StaffCopilotParameters.IsRevenueBreakdown(text),
        [{ Name: "doctor.get_my_queue" or "doctor.get_next_patient" or "doctor.get_my_appointments_today" or
            "doctor.find_patient_history" or "doctor.summarize_open_case" or "doctor.get_patient_summary" or
            "reception.get_today_appointments" or "reception.get_upcoming_appointments" or "reception.get_queue" or
            "reception.get_pending_change_requests" or "reception.get_unpaid_invoices" or
            "admin.get_revenue_report" or "admin.get_revenue_summary" or "admin.get_dashboard_metrics" or
            "admin.compare_overview" or "admin.count_appointments" }] => true,
        _ => false
    };

    private static string? FindNamedPatient(string text)
    {
        const string predicate = @"(?=\s+(?:(?:co|da|tung) |(?:hen|dat|den|kham|vao|nhung|qua|truoc|bao nhieu|may lan)\b)|$)";
        var subject = Regex.Match(text, @"\b(?:benh nhan|nguoi benh|dung ten|nguoi ten|chi|anh|ong|ba)\s+(?<name>[a-z]+(?:\s+[a-z]+){1,6}?)" + predicate);
        if (!subject.Success)
            subject = Regex.Match(text,
                @"^(?:(?:tra xem|xem|tim|truoc day toi co kham|cac lan toi tung kham|tim cac lan toi tung kham)\s+)?(?<name>[a-z]+(?:\s+[a-z]+){1,5}?)" + predicate);
        return subject.Success ? subject.Groups["name"].Value : null;
    }
}
