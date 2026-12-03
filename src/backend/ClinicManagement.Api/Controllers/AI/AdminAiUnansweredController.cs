using System.Text;
using ClinicManagement.Application.AI.Unanswered;
using ClinicManagement.Application.Common.Constants;
using ClinicManagement.Application.Common.Interfaces;
using ClinicManagement.Application.Common.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ClinicManagement.Api.Controllers.AI;

[ApiController]
[Route("api/v1/admin/ai-unanswered")]
[Authorize(Roles = RoleNames.Admin)]
public sealed class AdminAiUnansweredController(IAiUnansweredQuestionService service, IDateTimeProvider clock) : ControllerBase
{
    private static readonly string[] Roles = ["Patient", "Doctor", "Receptionist", "Admin", "Pharmacist", "DiagnosticTechnician"];

    [HttpGet]
    public async Task<IActionResult> Get([FromQuery] DateOnly? fromDate, [FromQuery] DateOnly? toDate,
        [FromQuery] string? role, [FromQuery] string? outcome, CancellationToken cancellationToken)
    {
        if (!TryQuery(fromDate, toDate, role, outcome, out var query, out var error)) return BadRequest(error);
        return Ok(ApiResponse<AiUnansweredReportDto>.Ok(await service.GetReportAsync(query, cancellationToken)));
    }

    [HttpGet("export")]
    public async Task<IActionResult> Export([FromQuery] DateOnly? fromDate, [FromQuery] DateOnly? toDate,
        [FromQuery] string? role, [FromQuery] string? outcome, CancellationToken cancellationToken)
    {
        if (!TryQuery(fromDate, toDate, role, outcome, out var query, out var error)) return BadRequest(error);
        var csv = await service.ExportCsvAsync(query, cancellationToken);
        var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv)).ToArray();
        return File(bytes, "text/csv; charset=utf-8", $"cau-hoi-chua-tra-loi-{query.FromDate:yyyyMMdd}-{query.ToDate:yyyyMMdd}.csv");
    }

    private bool TryQuery(DateOnly? fromDate, DateOnly? toDate, string? role, string? outcome,
        out AiUnansweredQuery query, out ApiErrorResponse? error)
    {
        var to = toDate ?? clock.VietnamToday;
        var from = fromDate ?? to.AddDays(-6);
        query = new(from, to, string.IsNullOrWhiteSpace(role) ? null : role, string.IsNullOrWhiteSpace(outcome) ? null : outcome);
        error = from > to || to.DayNumber - from.DayNumber > AiUnansweredRetention.Days
            ? new ApiErrorResponse { ErrorCode = "INVALID_DATE_RANGE", Message = $"Khoảng ngày phải hợp lệ và không quá {AiUnansweredRetention.Days} ngày." }
            : query.Role is { } r && !Roles.Contains(r)
                ? new ApiErrorResponse { ErrorCode = "INVALID_ROLE", Message = "Vai trò không hợp lệ." }
                : query.Outcome is { } o && !AiUnansweredOutcomes.All.Contains(o)
                    ? new ApiErrorResponse { ErrorCode = "INVALID_OUTCOME", Message = "Loại kết quả không hợp lệ." }
                    : null;
        return error is null;
    }
}
