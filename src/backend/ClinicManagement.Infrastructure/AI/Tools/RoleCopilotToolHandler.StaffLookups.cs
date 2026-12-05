using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using ClinicManagement.Application.AI.Conversation;
using ClinicManagement.Application.AI.Tools;
using ClinicManagement.Application.Appointments.Interfaces;
using ClinicManagement.Domain.Entities;
using ClinicManagement.Domain.Enums;
using ClinicManagement.Infrastructure.AI.Planning;
using ClinicManagement.Infrastructure.Common;
using Microsoft.EntityFrameworkCore;

namespace ClinicManagement.Infrastructure.AI.Tools;

internal sealed record StaffLookupAction(string Label, string Route);
internal sealed record StaffLookupRow(string[] Cells, StaffLookupAction[]? Actions = null)
{
    [System.Text.Json.Serialization.JsonIgnore]
    internal string? Reference { get; init; }
}
internal sealed record StaffLookupTable(string? Title, string[] Columns, IReadOnlyList<StaffLookupRow> Rows);
internal sealed record StaffLookupChoice(string Name, string Detail, string? Query = null);
internal sealed record StaffLookupCard(
    string Summary, StaffLookupTable[] Tables, string? Query = null, int? NextPage = null,
    StaffLookupAction[]? Actions = null, string[]? Suggestions = null, StaffLookupChoice[]? Choices = null,
    StaffLookupMetric[]? Metrics = null);

public sealed partial class RoleCopilotToolHandler
{
    private const int StaffPageSize = 20;
    private static readonly CultureInfo Vietnamese = CultureInfo.GetCultureInfo("vi-VN");
    private readonly IAppointmentAvailabilityPolicy? _staffAvailability;

    private static AiToolArgumentValidationResult? StaffLookupToolArguments(string name, JsonElement root)
    {
        var tool = AiRoleToolCatalog.DeterministicReadDefinitions.FirstOrDefault(t =>
            t.Name.Equals(name, StringComparison.OrdinalIgnoreCase) &&
            (t.ArgumentSchema.Any(a => a.Name == "page") || t.Name == "doctor.summarize_open_case"));
        if (tool is null) return null;
        if (tool.Name == "doctor.summarize_open_case")
            return HasExactlyOneResourceId(root, "appointmentId", "visitId") ? AiToolArgumentValidationResult.Valid() : StaffLookupInvalidArguments();

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var property in root.EnumerateObject())
        {
            var argument = tool.ArgumentSchema.FirstOrDefault(a => a.Name == property.Name);
            if (argument is null || !seen.Add(property.Name)) return StaffLookupInvalidArguments();
            var valid = argument.Type switch
            {
                AiToolArgumentType.String => property.Value.ValueKind == JsonValueKind.String &&
                    property.Value.GetString() is { Length: > 0 and <= 500 },
                AiToolArgumentType.Integer => property.Value.ValueKind == JsonValueKind.Number && property.Value.TryGetInt32(out var page) && page is >= 1 and <= 10000,
                AiToolArgumentType.Boolean => property.Value.ValueKind is JsonValueKind.True or JsonValueKind.False,
                _ => false
            };
            if (!valid) return StaffLookupInvalidArguments();
        }
        return tool.ArgumentSchema.Any(a => a.Required && !seen.Contains(a.Name))
            ? StaffLookupInvalidArguments()
            : AiToolArgumentValidationResult.Valid();
    }

    private static AiToolArgumentValidationResult StaffLookupInvalidArguments() =>
        AiToolArgumentValidationResult.Invalid("INVALID_TOOL_ARGUMENTS", "Tham số tra cứu không hợp lệ.");

    private async Task<AiToolExecutionResult> ExecuteStaffLookupAsync(AiToolInvocation invocation, AiToolExecutionContext context, CancellationToken ct)
    {
        var name = invocation.ToolName.Trim().ToLowerInvariant();
        var role = name.Split('.')[0] switch
        {
            "doctor" => AiActorRole.Doctor,
            "reception" => AiActorRole.Receptionist,
            "admin" => AiActorRole.Admin,
            _ => (AiActorRole?)null
        };
        if (role is null || !context.Roles.Contains(role.Value) || context.ActorId is null || context.ActorId != _currentUser.UserId)
            return ScopeDenied();

        using var json = JsonDocument.Parse(invocation.ArgumentsJson);
        var root = json.RootElement;
        var facilities = role == AiActorRole.Admin ? [] : await ResolveFacilityScopeAsync(context, role.Value.ToString(), ct);
        if (role != AiActorRole.Admin && facilities.Count == 0) return ScopeDenied();
        if (name == "doctor.summarize_open_case")
            return await SummarizeOpenCaseAsync(context, facilities, invocation.ArgumentsJson, ct);
        if (!root.TryGetProperty("query", out var query)) return StaffLookupUnknown();

        var request = AiTextNormalizer.NormalizeForComparison(query.GetString());
        if (name == "doctor.summarize_case_by_code")
            return await SummarizeDoctorCaseByCodeAsync(context, facilities, DisplayCodeSearch.Canonical(request), ct);
        if (name == "admin.compare_revenue")
            return await CompareStaffRevenueAsync(request, ct);
        if (name == "doctor.case_reason")
            return await GetDoctorCaseReasonAsync(context, facilities, request, ct);
        if (name == "doctor.patient_allergies")
            return await GetDoctorPatientAllergiesAsync(context, facilities, root.GetProperty("patient").GetString()!, ct);
        if (name == "doctor.period_stats")
            return await GetDoctorPeriodStatsAsync(context, facilities, request, ct);
        var period = StaffCopilotPeriod.Parse(request, _clock.VietnamToday,
            usePreviousYearForFutureMonth: name == "admin.revenue_by_department");
        if (period is null)
            return AiToolExecutionResult.Failed("STAFF_DATE_UNRECOGNIZED", "Tôi chưa xác định được khoảng ngày. Hãy nhập ngày theo dạng 26/11/2026 hoặc một khoảng như từ 01/11 đến 28/11/2026.");
        var page = root.TryGetProperty("page", out var pageNode) ? pageNode.GetInt32() : 1;

        return name switch
        {
            "doctor.list_cases_by_date" => await ListDoctorCasesAsync(context, facilities, period, request, Flag(root, "countOnly"), page, ct),
            "doctor.find_patient_history" => await FindDoctorHistoryAsync(context, facilities, period, request, root.GetProperty("patient").GetString()!, page, ct),
            "reception.list_appointments_by_date" => await ListReceptionAppointmentsAsync(facilities, period, request, Flag(root, "rank"), Flag(root, "countOnly"), page, ct),
            "reception.find_patient_appointments" => await FindReceptionAppointmentsAsync(facilities, period, request, root.GetProperty("patient").GetString()!, page, ct),
            "reception.list_available_slots" => await ListReceptionSlotsAsync(facilities, period, request, page, ct),
            "admin.list_leaves_by_date" => await ListAdminLeavesAsync(period, request, page, ct),
            "admin.department_occupancy" => await RankDepartmentOccupancyAsync(period, request, page, ct),
            "admin.count_new_patients" => await CountNewPatientsAsync(period, request, ct),
            "admin.compare_overview" => await CompareStaffOverviewAsync(period, ct),
            "admin.count_appointments" => await CountAdminAppointmentsAsync(period, request, Flag(root, "rank"), ct),
            "admin.list_open_visits" => await ListOpenVisitsAsync(period, request, page, ct),
            "admin.revenue_by_department" => await GetStaffRevenueAsync(period, request, Flag(root, "byDepartment"), page, ct),
            "admin.analyze_no_shows" => await AnalyzeNoShowsAsync(period, request, page, ct),
            "admin.unanswered_questions" => await ListUnansweredQuestionsAsync(WeekWhenDefault(period), ct),
            "admin.operational_suggestions" => await GetOperationalSuggestionsAsync(WeekWhenDefault(period), ct),
            _ => StaffLookupUnknown()
        };
    }

    private StaffCopilotPeriod WeekWhenDefault(StaffCopilotPeriod period) =>
        period.IsDefault ? StaffCopilotPeriod.Parse("tuan nay", _clock.VietnamToday)! : period;

    private static AiToolExecutionResult StaffLookupUnknown() =>
        AiToolExecutionResult.Failed("UNKNOWN_TOOL", "Trợ lý chưa hỗ trợ tra cứu này.");

    private static bool Flag(JsonElement root, string name) => root.TryGetProperty(name, out var value) && value.GetBoolean();

    private AiToolExecutionResult StaffTable(StaffCopilotPeriod period, string summary, StaffLookupTable[] tables,
        string? query = null, int? nextPage = null, StaffLookupAction[]? actions = null, string[]? suggestions = null,
        StaffLookupChoice[]? choices = null, string? title = null, StaffLookupMetric[]? metrics = null)
    {
        var message = $"{title ?? period.Label}\n{summary}";
        return Completed(new StaffLookupCard(summary, tables, nextPage.HasValue ? query : null, nextPage, actions, suggestions, choices, metrics),
            "staff_lookup", message);
    }

    private static int? NextStaffPage(int page, int total) => total > page * StaffPageSize ? page + 1 : null;
    private static int StaffOffset(int page) => (page - 1) * StaffPageSize;
    private static string Date(DateOnly day) => day.ToString("dd/MM/yyyy", Vietnamese);
    private static string IsoDate(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    private static string NumberText(int value) => value.ToString("N0", Vietnamese);
    private static string Money(decimal value) => $"{value.ToString("N0", Vietnamese)} ₫";
    private static string Percent(decimal value) => $"{value.ToString("0.#", Vietnamese)}%";
    private static string Time(TimeOnly time) => time.ToString("HH:mm", CultureInfo.InvariantCulture);
    private static string? Age(DateOnly? birthDate, DateOnly date)
    {
        if (birthDate is not { } birth || birth > date) return null;
        return (date.Year - birth.Year - (birth.AddYears(date.Year - birth.Year) > date ? 1 : 0)).ToString(Vietnamese);
    }

    private IQueryable<PatientVisit> DoctorVisits(AiToolExecutionContext context, HashSet<long> facilities) =>
        _db.PatientVisits.AsNoTracking().Where(v => facilities.Contains(v.FacilityId) && v.AssignedDoctor != null && v.AssignedDoctor.UserId == context.ActorId);

    private IQueryable<Appointment> DoctorAppointments(AiToolExecutionContext context, HashSet<long> facilities) =>
        ReceptionAppointments(facilities).Where(a => a.Doctor.UserId == context.ActorId && a.PatientVisit == null);

    private IQueryable<Appointment> ReceptionAppointments(HashSet<long> facilities) =>
        _db.Appointments.AsNoTracking().Where(a => a.FacilityId.HasValue && facilities.Contains(a.FacilityId.Value));

    private static IQueryable<Appointment> FilterStaffAppointmentShift(IQueryable<Appointment> appointments,
        (int StartHour, int EndHour)? shift)
    {
        if (shift is not { } hours) return appointments;
        var start = new TimeOnly(hours.StartHour, 0);
        if (hours.EndHour == 24) return appointments.Where(a => a.StartTime >= start);
        var end = new TimeOnly(hours.EndHour, 0);
        return appointments.Where(a => a.StartTime >= start && a.StartTime < end);
    }

    private async Task<List<StaffPatientMatch>> MatchStaffPatientsAsync(IQueryable<Patient> scope, string patient, CancellationToken ct)
    {
        var normalized = AiTextNormalizer.NormalizeForComparison(patient);
        var term = Regex.Replace(normalized, @"^(?:(?:theo|ten|co|so dien thoai|sdt|ma(?: benh nhan| nguoi benh| benh an| ho so)?|mrn)\b[\s:]+)+", "").Trim();
        if (term.Length < 2) return [];
        var compact = DisplayCodeSearch.Canonical(term);
        if (Regex.IsMatch(term, @"^\+?\d[\d .-]+$"))
        {
            var phone = Regex.Replace(term, @"\D", "");
            scope = scope.Where(p => p.PhoneNumber != null &&
                p.PhoneNumber.Replace(" ", "").Replace("-", "").Replace(".", "").Replace("+", "") == phone);
        }
        else if (Regex.IsMatch(term, @"^(?:bn\s*\d+|[a-z0-9]+(?:-[a-z0-9]+)+)$"))
        {
            scope = scope.Where(p => p.ShortCode == compact || p.MedicalRecordNumber.ToUpper() == compact);
        }
        else
        {
            var matches = new List<StaffPatientMatch>();
            await foreach (var row in StaffPatientRows(scope).AsAsyncEnumerable().WithCancellation(ct))
                if (ContainsPhrase(AiTextNormalizer.NormalizeForComparison(row.Name), term))
                    matches.Add(row);
            return matches;
        }
        return await StaffPatientRows(scope).ToListAsync(ct);
    }

    private static IQueryable<StaffPatientMatch> StaffPatientRows(IQueryable<Patient> scope) =>
        scope.OrderBy(p => p.FullName).ThenBy(p => p.Id)
            .Select(p => new StaffPatientMatch(p.Id, p.FullName, p.ShortCode ?? p.MedicalRecordNumber, p.PhoneNumber, p.DateOfBirth));

    private sealed record StaffPatientMatch(long Id, string Name, string Code, string? Phone, DateOnly? BirthDate);
}
