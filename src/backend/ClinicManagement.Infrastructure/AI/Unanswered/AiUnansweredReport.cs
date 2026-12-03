using ClinicManagement.Application.AI.Unanswered;
using ClinicManagement.Application.Common.Interfaces;
using ClinicManagement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ClinicManagement.Infrastructure.AI.Unanswered;

internal static class AiUnansweredReport
{
    private const int MaxRows = 10_000;

    public static async Task<AiUnansweredReportDto> BuildAsync(AppDbContext db, IDateTimeProvider clock, AiUnansweredQuery query,
        CancellationToken ct)
    {
        var from = clock.ConvertVietnamToUtc(query.FromDate.ToDateTime(TimeOnly.MinValue));
        var to = clock.ConvertVietnamToUtc(query.ToDate.AddDays(1).ToDateTime(TimeOnly.MinValue));
        var rows = db.AiUnansweredQuestions.AsNoTracking().Where(x => x.OccurredAtUtc >= from && x.OccurredAtUtc < to);
        if (!string.IsNullOrWhiteSpace(query.Role)) rows = rows.Where(x => x.Role == query.Role);
        if (!string.IsNullOrWhiteSpace(query.Outcome)) rows = rows.Where(x => x.Outcome == query.Outcome);
        var items = await rows.OrderByDescending(x => x.OccurredAtUtc).ThenByDescending(x => x.Id).Take(MaxRows)
            .Select(x => new { x.OccurredAtUtc, x.Role, x.Outcome, x.IntentGroup, x.MaskedQuestion, x.Fingerprint })
            .ToListAsync(ct);
        var groups = items.GroupBy(x => x.Fingerprint.Length == 0 ? x.MaskedQuestion : x.Fingerprint)
            .Select(g => new AiUnansweredGroupDto(
                g.First().MaskedQuestion, g.Count(),
                g.Select(x => x.Role).Distinct().Order(StringComparer.Ordinal).ToArray(),
                AiUnansweredOutcomes.All.Where(o => g.Any(x => x.Outcome == o)).ToArray(),
                g.GroupBy(x => x.IntentGroup).OrderByDescending(x => x.Count()).ThenBy(x => x.Key, StringComparer.Ordinal).First().Key,
                g.First().OccurredAtUtc))
            .OrderByDescending(g => g.Count).ThenByDescending(g => g.LastSeenAtUtc).ThenBy(g => g.Question, StringComparer.Ordinal)
            .ToArray();
        return new(query.FromDate, query.ToDate, items.Count,
            items.Count(x => x.Outcome == AiUnansweredOutcomes.Unclear),
            items.Count(x => x.Outcome == AiUnansweredOutcomes.Unsupported),
            items.Count(x => x.Outcome == AiUnansweredOutcomes.Error), groups,
            items.Count(x => x.Outcome == AiUnansweredOutcomes.MissingInfo));
    }

    public static Task<int> PurgeAsync(AppDbContext db, DateTime nowUtc, CancellationToken ct)
    {
        var cutoff = nowUtc.AddDays(-AiUnansweredRetention.Days);
        return db.AiUnansweredQuestions.Where(x => x.OccurredAtUtc < cutoff).ExecuteDeleteAsync(ct);
    }

    public static string RoleLabel(string role) => role switch
    {
        "Patient" => "Bệnh nhân",
        "Doctor" => "Bác sĩ",
        "Receptionist" => "Lễ tân",
        "Admin" => "Quản trị",
        "Pharmacist" => "Dược sĩ",
        "DiagnosticTechnician" => "Kỹ thuật viên",
        _ => role
    };
}
