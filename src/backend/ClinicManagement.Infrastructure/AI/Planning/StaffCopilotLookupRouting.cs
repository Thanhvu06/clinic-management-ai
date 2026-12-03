using System.Text.Json;
using System.Text.RegularExpressions;
using ClinicManagement.Application.AI;
using ClinicManagement.Application.AI.DTOs;
using ClinicManagement.Application.AI.Planning;
using ClinicManagement.Application.AI.Tools;
using ClinicManagement.Infrastructure.Common;

namespace ClinicManagement.Infrastructure.AI.Planning;

internal static class StaffCopilotLookupRouting
{
    internal static bool AsksForUnarrivedAppointments(string text) =>
        Regex.IsMatch(text, @"\b(?:chua (?:den|toi|tiep nhan|check[- ]?in)|chua thay den)\b") &&
        Regex.IsMatch(text, @"\b(?:hen|lich|dat|ai|benh nhan|nguoi benh|khach)\b");

    public static bool Applies(AiActorRole role) => role is AiActorRole.Doctor or AiActorRole.Receptionist or AiActorRole.Admin;

    public static AiPlannerDecision? Plan(AiCopilotPlanningContext context, string text)
    {
        bool Has(string pattern) => Regex.IsMatch(text, pattern, RegexOptions.CultureInvariant);
        var dated = StaffCopilotPeriod.HasDate(text);
        var schedule = Has(@"\b(?:lich hen|cuoc hen|lich kham|luot hen)\b") || Has(@"\b(?:bao nhieu|so luong|dem)\s+(?:lich|cuoc hen)\b") ||
            Has(@"\blich (?:da|chua|dang|bi) (?:xac nhan|huy|tiep nhan|check in|vang mat|hoan tat)\b");
        if (!Applies(context.Role)) return null;
        if (context.Role != AiActorRole.Doctor && Has(@"\b(?:chan doan|toa thuoc|don thuoc|ket qua can lam sang|ket qua xet nghiem|ho so lam sang|sinh hieu|tien su|di ung)\b|(?<!ma )\bbenh an\b"))
            return Unsupported(context.Role, context.Role == AiActorRole.Admin
                ? "Quản trị chỉ xem được số liệu tổng hợp."
                : "Lễ tân được tra lịch hẹn, thông tin hành chính và lý do khám.");

        if (context.Role == AiActorRole.Doctor)
        {
            var allergy = Regex.Match(text.TrimEnd(' ', '.', '!', '?'),
                @"\b(?:benh nhan|nguoi benh)\s+(?<name>.+?)\s+(?:co (?:bi )?|bi |tung |da )?(?:di ung|tien su di ung)\b");
            if (!allergy.Success)
                allergy = Regex.Match(text.TrimEnd(' ', '.', '!', '?'),
                    @"\b(?:di ung|tien su di ung)\b.*\b(?:benh nhan|nguoi benh)\s+(?<name>.+)$");
            if (allergy.Success)
                return Read("doctor.patient_allergies", AiChatIntentTypes.PatientSummary,
                    new { query = text, patient = allergy.Groups["name"].Value });
            var caseCode = Regex.Match(text, @"\b(?:lk|lh|bn)\s*\d+\b", RegexOptions.CultureInvariant);
            if (caseCode.Success && Has(@"\b(?:tom tat|tom luoc|tong hop)\b"))
                return Read("doctor.summarize_case_by_code", AiChatIntentTypes.PatientSummary,
                    new { query = DisplayCodeSearch.Canonical(caseCode.Value) });
            if (Has(@"\b(?:tom tat|tom luoc|tong hop)\b") && Has(@"\b(?:dang mo|dang kham|hien tai)\b") &&
                !Has(@"\b(?:chi dinh|xet nghiem|can lam sang|don thuoc|toa thuoc)\b"))
            {
                var current = context.CurrentTurnResource;
                if (current.VisitId.HasValue)
                    return Read("doctor.summarize_open_case", AiChatIntentTypes.PatientSummary, new { visitId = current.VisitId.Value });
                if (current.AppointmentId.HasValue)
                    return Read("doctor.summarize_open_case", AiChatIntentTypes.PatientSummary, new { appointmentId = current.AppointmentId.Value });
                return Unsupported(context.Role, "Hãy mở bàn khám của ca được phân công để xem tóm tắt.");
            }
            var patient = Regex.Match(StaffCopilotPeriod.WithoutDates(text).TrimEnd(' ', '?', '.', '!'),
                @"\b(?:tim|tra cuu|tom tat(?: ho so)?)\s+(?:(?:benh nhan|nguoi benh)\s+|(?=bn\s*\d))(?<name>.+)$");
            if (patient.Success && !Has(@"\b(?:tiep theo|hien tai|dang mo|dang kham|cho kham)\b"))
                return Read("doctor.find_patient_history", AiChatIntentTypes.PatientSummary, new { query = text, patient = patient.Groups["name"].Value });
            if (IsDoctorPeriodStats(text))
                return Read("doctor.period_stats", AiChatIntentTypes.QueueLookup, new { query = text });
            if (Has(@"\b(?:lich lam viec|lich truc|ca truc|nghi phep)\b") ||
                Has(@"^(?:hom nay toi kham ai|danh sach benh nhan hom nay)[?!.]*$") ||
                Has(@"\b(?:benh nhan|nguoi benh|luot)\b") && Has(@"\b(?:cho kham|cho den luot|tiep theo|ke tiep)\b") &&
                !StaffCopilotPeriod.HasDate(text.Replace("hom nay", "", StringComparison.Ordinal)))
                return null;
            if (schedule || Has(@"\b(?:kham (?:nhung )?(?:ai|benh nhan nao|nguoi benh nao)|kham bao nhieu|bao nhieu (?:ca|luot|benh nhan)|danh sach (?:benh nhan|nguoi benh|ca kham|luot kham))\b") ||
                dated && Has(@"\b(?:kham ai|ca kham|luot kham|hang doi|co (?:nhung |nhieu )?(?:benh nhan|nguoi benh) nao)\b") ||
                dated && StaffCopilotPeriod.WithoutDates(text).Trim(' ', '?', '.', '!').Length == 0)
                return Read("doctor.list_cases_by_date", AiChatIntentTypes.QueueLookup, new { query = text, countOnly = Has(@"\b(?:bao nhieu|so luong|dem)\b") });
            return null;
        }

        if (context.Role == AiActorRole.Receptionist)
        {
            if (AsksForUnarrivedAppointments(text) && dated)
                return Read("reception.list_appointments_by_date", AiChatIntentTypes.ViewAppointments,
                    new { query = text, countOnly = Has(@"\b(?:bao nhieu|so luong|dem)\b") });
            if (Has(@"\b(?:hom nay|trong ngay|sang nay)\b") && !Has(@"\b(?:khoa|bac si|benh nhan|nguoi benh|dong nhat|bao nhieu|trang thai|xac nhan|vang mat|tiep nhan|da huy|hoan tat|gio)\b") &&
                !StaffCopilotPeriod.HasDate(Regex.Replace(text, @"\b(?:hom nay|trong ngay|sang nay)\b", "")))
                return null;
            if (schedule && (Has(@"\b(?:yeu cau|de nghi)\b.*\b(?:doi|huy)\b") || Has(@"\b(?:check[- ]?in|tiep nhan) lich hen\b")))
                return null;
            if (Has(@"\b(?:con (?:gio|slot|khung gio)|(?:gio|lich|khung gio|slot) trong|gio nao con)\b"))
                return Read("reception.list_available_slots", AiChatIntentTypes.ViewAppointments, new { query = text });
            var cleaned = StaffCopilotPeriod.WithoutDates(text).TrimEnd(' ', '?', '.', '!');
            var patient = Regex.Match(cleaned, @"\b(?:benh nhan|nguoi benh)\s+(?<name>.+?)(?:\s+co (?:nhung |bao nhieu )?(?:lich hen|cuoc hen)(?: nao| gi)?)?$");
            var identifier = Regex.Match(cleaned, @"\b(?<name>(?:so dien thoai|sdt)\s*[: ]\s*\+?[\d .-]{8,18}|(?:ma\s+)?bn\s*\d+)\b");
            if (schedule && (patient.Success || identifier.Success))
                return Read("reception.find_patient_appointments", AiChatIntentTypes.ViewAppointments, new { query = text, patient = (identifier.Success ? identifier : patient).Groups["name"].Value });
            var pending = Has(@"\blich (?:dang )?(?:cho|chua) xac nhan\b");
            if ((schedule || pending) && !Has(DisplayCodeSearch.AppointmentPattern) &&
                !Has(@"\b(?:ma lich hen|sap toi)\b") &&
                (dated || !Has(@"\b(?:tra cuu|tim|kiem tra)\s+(?:ma )?(?:lich hen|cuoc hen)\b") || Has(@"\b(?:khoa|bac si|trang thai)\b")))
                return Read("reception.list_appointments_by_date", AiChatIntentTypes.ViewAppointments,
                    new { query = text, rank = Has(@"\b(?:dong nhat|nhieu nhat|xep hang)\b"), countOnly = Has(@"\b(?:bao nhieu|so luong|dem)\b") });
            return null;
        }

        if (Has(@"\b(?:xoa|sua|cap nhat|chinh sua|vo hieu hoa)\b")) return null;
        if (dated && Has(@"\b(?:nghi phep|don xin nghi|don nghi|bac si nao nghi|ai nghi)\b"))
            return Read("admin.list_leaves_by_date", AiChatIntentTypes.AdminMetrics, new { query = text });
        if (Has(@"\b(?:benh nhan moi|nguoi benh moi|ho so benh nhan moi|ho so moi)\b"))
            return Read("admin.count_new_patients", AiChatIntentTypes.AdminMetrics, new { query = text });
        if (dated && Has(@"\b(?:chuyen )?khoa\b") &&
            (Has(@"\b(?:lap day|lap slot|lap khung gio|kin lich)\b") ||
             !schedule && Has(@"\b(?:dong nhat|nhieu lich nhat|nhieu hen nhat|xep hang)\b")))
            return Read("admin.department_occupancy", AiChatIntentTypes.AdminMetrics, new { query = text });
        if (Has(@"\b(?:bot|tro ly|chatbot|chat bot|copilot)\b") &&
            Has(@"\b(?:(?:khong|chua) (?:tra loi|hieu|ho tro)|tra loi (?:khong|chua) duoc|bi loi)\b"))
            return Read("admin.unanswered_questions", AiChatIntentTypes.AdminMetrics, new { query = text });
        if (Has(@"\b(?:can cai thien|cai thien gi|cai thien (?:van hanh|tuan|thang|hom)|goi y van hanh|van de van hanh|diem nghen)\b"))
            return Read("admin.operational_suggestions", AiChatIntentTypes.AdminMetrics, new { query = text });
        if (Has(@"\b(?:luot|ca) kham\b") && Has(@"\bdang mo\b"))
            return Read("admin.list_open_visits", AiChatIntentTypes.AdminMetrics, new { query = text });
        if (Has(@"\b(?:vang mat|bo hen|no[ -]?show)\b") &&
            Has(@"\b(?:khoa|ti le|ty le|phan tich|giam|khung gio)\b"))
            return Read("admin.analyze_no_shows", AiChatIntentTypes.AdminMetrics, new { query = text });
        if (schedule && !Has(@"\bdoanh thu\b") && Has(@"\b(?:bao nhieu|so luong|dem|dong nhat|nhieu nhat|xep hang)\b"))
            return Read("admin.count_appointments", AiChatIntentTypes.AdminMetrics,
                new { query = text, rank = Has(@"\b(?:dong nhat|nhieu nhat|xep hang)\b") });
        if (Has(@"\bdoanh thu\b") && Has(@"\bso voi\b|\bvoi (?:thang|tuan|quy)\b") && Has(@"\b(?:thang|tuan|quy|ky truoc)\b"))
            return Read("admin.compare_revenue", AiChatIntentTypes.AdminMetrics, new { query = text });
        if (Has(@"\bdoanh thu\b") && (Has(@"\b(?:theo|tung|moi) (?:chuyen )?khoa\b") ||
            dated && !UsesExistingRevenuePeriod(text)))
            return Read("admin.revenue_by_department", AiChatIntentTypes.AdminMetrics, new { query = text, byDepartment = Has(@"\bkhoa\b") });
        if (Has(@"\b(?:tong quan|chi so|dashboard|bao cao tong hop|thong ke (?:lich hen|luot kham))\b"))
        {
            if (Has(@"\b(?:chi so|dashboard)\b") && (!dated || Has(@"\bhom nay\b")))
                return null;
            return Read("admin.compare_overview", AiChatIntentTypes.AdminMetrics, new { query = text });
        }
        return null;
    }

    private static bool IsDoctorPeriodStats(string text)
    {
        bool Has(string pattern) => Regex.IsMatch(text, pattern, RegexOptions.CultureInvariant);
        if (Has(@"\b(?:benh nhan|nguoi benh|luot) (?:tiep theo|ke tiep)\b")) return false;
        return Has(@"\b(?:thong ke|so voi|so sanh|thoi gian kham trung binh|tai kham|(?:hay|thuong) chan doan|chan doan (?:nhieu|pho bien|hay gap)|chan doan\b.{0,45}\b(?:nhieu nhat|thuong gap)|thuoc (?:da ke|ke nhieu|hay ke))\b") ||
            Has(@"\b(?:thang|quy) (?:nay|truoc)\b|\bthang \d{1,2}(?:/\d{4})?\b") &&
            Has(@"\b(?:kham (?:duoc )?bao nhieu|bao nhieu (?:ca|luot|benh nhan))\b");
    }

    private static bool UsesExistingRevenuePeriod(string text)
    {
        const string date = @"(?:\d{1,2}/\d{1,2}/\d{4}|\d{4}-\d{2}-\d{2})";
        var period = Regex.Match(text, $@"\b(?:tu (?:ngay )?{date} den (?:ngay )?{date}|hom nay|hom qua|tuan nay|thang nay|thang truoc|\d+ ngay (?:qua|gan day)|(?:ngay )?{date})\b");
        return period.Success && !StaffCopilotPeriod.HasDate(text.Remove(period.Index, period.Length));
    }

    public static AiPlannerDecision Unsupported(AiActorRole role, string? detail = null)
    {
        var examples = role switch
        {
            AiActorRole.Doctor => "Danh sách bệnh nhân tôi khám ngày mai · Tuần này tôi khám bao nhiêu ca? · Tóm tắt bệnh nhân đang mở",
            AiActorRole.Receptionist => "Lịch hẹn ngày mai khoa Nhi · Ngày mai khoa nào đông nhất? · Khoa Da liễu sáng mai còn giờ nào?",
            _ => "Tổng quan tuần này · Doanh thu tháng này theo khoa · Khoa nào hay bị vắng mặt?"
        };
        var message = $"{detail ?? "Trợ lý chưa hỗ trợ nội dung này."}\nBạn có thể hỏi\n{examples}";
        return new()
        {
            PlannerMode = AiPlannerModes.Deterministic, Intent = AiChatIntentTypes.ClarificationRequired,
            SubIntent = "StaffLookupUnsupported", Confidence = 1m, Message = message, Clarification = message
        };
    }

    internal static AiPlannerDecision Read(string tool, string intent, object arguments) => new()
    {
        PlannerMode = AiPlannerModes.Deterministic, Intent = intent, SubIntent = "StaffLookup", Confidence = 1m,
        ToolCalls = [new AiPlannerToolCall { Name = tool, Version = "1.0", Arguments = JsonSerializer.SerializeToElement(arguments) }]
    };
}
