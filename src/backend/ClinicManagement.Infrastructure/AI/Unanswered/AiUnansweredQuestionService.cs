using System.Globalization;
using System.Text;
using ClinicManagement.Application.AI.DTOs;
using ClinicManagement.Application.AI.Unanswered;
using ClinicManagement.Application.Common.Interfaces;
using ClinicManagement.Domain.Entities;
using ClinicManagement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ClinicManagement.Infrastructure.AI.Unanswered;

public sealed class AiUnansweredQuestionService(
    AppDbContext db, IDateTimeProvider clock, IServiceScopeFactory scopes, IMemoryCache nameCache,
    ILogger<AiUnansweredQuestionService> logger)
    : IAiUnansweredQuestionService
{
    public Task RecordStaffTurnAsync(string? question, AiCopilotResponseDto response, CancellationToken cancellationToken = default) =>
        AiUnansweredClassifier.ForStaff(response) is { } outcome
            ? RecordAsync(ChannelFor(response.Role), response.Role, question, outcome, cancellationToken)
            : Task.CompletedTask;

    public Task RecordPatientTurnAsync(string? question, AiChatResponseDto response, CancellationToken cancellationToken = default) =>
        AiUnansweredClassifier.ForPatient(response) is { } outcome
            ? RecordAsync(AiUnansweredChannels.PatientChat, "Patient", question, outcome, cancellationToken)
            : Task.CompletedTask;

    public Task RecordErrorAsync(string channel, string role, string? question, CancellationToken cancellationToken = default) =>
        RecordAsync(channel, role, question, AiUnansweredOutcomes.Error, cancellationToken);

    public Task<AiUnansweredReportDto> GetReportAsync(AiUnansweredQuery query, CancellationToken cancellationToken = default) =>
        AiUnansweredReport.BuildAsync(db, clock, query, cancellationToken);

    public async Task<string> ExportCsvAsync(AiUnansweredQuery query, CancellationToken cancellationToken = default)
    {
        var report = await GetReportAsync(query, cancellationToken);
        var csv = new StringBuilder("Câu hỏi (đã che),Số lần,Loại,Vai trò,Nhóm ý định,Lần gần nhất\r\n");
        foreach (var group in report.Groups)
            csv.AppendJoin(',', new[]
            {
                group.Question, group.Count.ToString(CultureInfo.InvariantCulture),
                string.Join("; ", group.Outcomes.Select(AiUnansweredOutcomes.Label)),
                string.Join("; ", group.Roles.Select(AiUnansweredReport.RoleLabel)), group.IntentGroup,
                clock.ConvertUtcToVietnam(group.LastSeenAtUtc).ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture)
            }.Select(Cell)).Append("\r\n");
        return csv.ToString();
    }

    public Task<int> PurgeExpiredAsync(CancellationToken cancellationToken = default) =>
        AiUnansweredReport.PurgeAsync(db, clock.UtcNow, cancellationToken);

    private async Task RecordAsync(string channel, string role, string? question, string outcome, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(question)) return;
        try
        {
            // A fresh context: the chat's own context may hold failed, unsaved changes after an error.
            await using var scope = scopes.CreateAsyncScope();
            var writer = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var masked = await AiQuestionMasker.MaskAsync(writer, nameCache, question, ct);
            if (masked.Length > 500) masked = masked[..500];
            writer.AiUnansweredQuestions.Add(new AiUnansweredQuestion
            {
                OccurredAtUtc = clock.UtcNow, Channel = channel, Role = role.Length > 32 ? role[..32] : role, Outcome = outcome,
                IntentGroup = AiUnansweredClassifier.IntentGroup(masked), MaskedQuestion = masked,
                Fingerprint = AiUnansweredClassifier.Fingerprint(masked)
            });
            await writer.SaveChangesAsync(ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Không ghi nhận được câu hỏi chưa trả lời ({Outcome}).", outcome);
        }
    }

    private static string ChannelFor(string role) =>
        role == "Patient" ? AiUnansweredChannels.PatientChat : AiUnansweredChannels.StaffCopilot;

    private static string Cell(string value)
    {
        if (value.Length > 0 && "=+-@\t\r".Contains(value[0])) value = "'" + value;
        return value.IndexOfAny([',', '"', '\n', '\r']) >= 0 ? $"\"{value.Replace("\"", "\"\"")}\"" : value;
    }
}
