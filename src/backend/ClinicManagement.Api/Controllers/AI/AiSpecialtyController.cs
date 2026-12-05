using System.Threading;
using System.Threading.Tasks;
using ClinicManagement.Application.AI.DTOs;
using ClinicManagement.Application.AI.Interfaces;
using ClinicManagement.Application.AI.Tools;
using ClinicManagement.Application.AI.Unanswered;
using ClinicManagement.Application.Common.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ClinicManagement.Api.Controllers.AI;

[ApiController]
[Route("api/v1/ai")]
public class AiSpecialtyController : ControllerBase
{
    private readonly IAiSpecialtyService _aiSpecialtyService;
    private readonly IAiUnansweredQuestionService _unanswered;

    public AiSpecialtyController(IAiSpecialtyService aiSpecialtyService, IAiUnansweredQuestionService unanswered)
    {
        _aiSpecialtyService = aiSpecialtyService;
        _unanswered = unanswered;
    }

    [HttpPost("specialty-suggestions")]
    [AllowAnonymous] // Assuming patient can use this before logging in or while logged in, up to requirements
    [Microsoft.AspNetCore.RateLimiting.EnableRateLimiting("ai_endpoint")]
    public async Task<IActionResult> SuggestSpecialty([FromBody] AiSuggestionRequestDto request, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            return Ok(ApiResponse<AiSuggestionResponseDto>.Ok(new AiSuggestionResponseDto { Outcome = "INVALID_INPUT" }));
        }

        var result = await _aiSpecialtyService.GetSuggestionsAsync(request, cancellationToken);
        
        return Ok(ApiResponse<AiSuggestionResponseDto>.Ok(result, "Xử lý thành công."));
    }

    [HttpPost("chat")]
    [Authorize(Roles = "Patient")]
    [Microsoft.AspNetCore.RateLimiting.EnableRateLimiting("AiChatPolicy")]
    public async Task<IActionResult> Chat(
        [FromBody] AiChatRequestDto request, [FromServices] IAiSafetyGuard safetyGuard, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(request.Intent) && !AiChatIntentTypes.IsAllowed(request.Intent))
        {
            return BadRequest(new ApiErrorResponse
            {
                ErrorCode = "INVALID_AI_INTENT",
                Message = "Thao tác AI không được hỗ trợ."
            });
        }

        if (!ModelState.IsValid)
        {
            return Ok(ApiResponse<AiChatResponseDto>.Ok(new AiChatResponseDto { Reply = "Dữ liệu không hợp lệ." }));
        }

        AiChatResponseDto result;
        try
        {
            result = await _aiSpecialtyService.ChatAsync(request, cancellationToken);
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            // Câu cấp cứu/tự hại không được lưu, kể cả khi đã che, vì là dữ liệu sức khỏe nhạy cảm.
            var safety = safetyGuard.Inspect(request.Message);
            if (!safety.IsEmergency && !safety.IsSelfHarm)
                await _unanswered.RecordErrorAsync(AiUnansweredChannels.PatientChat, "Patient", request.Message, CancellationToken.None);
            throw;
        }
        await _unanswered.RecordPatientTurnAsync(request.Message, result, cancellationToken);

        return Ok(ApiResponse<AiChatResponseDto>.Ok(result, "Xử lý thành công."));
    }
}
