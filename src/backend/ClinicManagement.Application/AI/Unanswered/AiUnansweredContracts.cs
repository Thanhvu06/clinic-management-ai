using ClinicManagement.Application.AI.DTOs;

namespace ClinicManagement.Application.AI.Unanswered;

public static class AiUnansweredOutcomes
{
    public const string Unclear = "Unclear";
    public const string Unsupported = "Unsupported";
    public const string Error = "Error";
    public static readonly IReadOnlyList<string> All = [Unclear, Unsupported, Error];

    public static string Label(string outcome) => outcome switch
    {
        Unclear => "Không hiểu",
        Unsupported => "Không hỗ trợ",
        Error => "Lỗi",
        _ => outcome
    };
}

public static class AiUnansweredChannels
{
    public const string PatientChat = "patient-chat";
    public const string StaffCopilot = "staff-copilot";
}

public static class AiUnansweredRetention
{
    public const int Days = 90;
}

public sealed record AiUnansweredQuery(DateOnly FromDate, DateOnly ToDate, string? Role = null, string? Outcome = null);

public sealed record AiUnansweredGroupDto(
    string Question, int Count, IReadOnlyList<string> Roles, IReadOnlyList<string> Outcomes,
    string IntentGroup, DateTime LastSeenAtUtc);

public sealed record AiUnansweredReportDto(
    DateOnly FromDate, DateOnly ToDate, int Total, int Unclear, int Unsupported, int Error,
    IReadOnlyList<AiUnansweredGroupDto> Groups);

public interface IAiUnansweredQuestionService
{
    Task RecordStaffTurnAsync(string? question, AiCopilotResponseDto response, CancellationToken cancellationToken = default);
    Task RecordPatientTurnAsync(string? question, AiChatResponseDto response, CancellationToken cancellationToken = default);
    Task RecordErrorAsync(string channel, string role, string? question, CancellationToken cancellationToken = default);
    Task<AiUnansweredReportDto> GetReportAsync(AiUnansweredQuery query, CancellationToken cancellationToken = default);
    Task<string> ExportCsvAsync(AiUnansweredQuery query, CancellationToken cancellationToken = default);
    Task<int> PurgeExpiredAsync(CancellationToken cancellationToken = default);
}
