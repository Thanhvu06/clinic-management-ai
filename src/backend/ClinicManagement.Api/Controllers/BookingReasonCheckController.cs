using ClinicManagement.Application.Appointments.DTOs;
using ClinicManagement.Application.Common.Constants;
using ClinicManagement.Application.Common.Models;
using ClinicManagement.Infrastructure.Appointments;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace ClinicManagement.Api.Controllers;

[ApiController]
[Route("api/v1/appointments/reason-check")]
[Authorize(Roles = RoleNames.Patient), EnableRateLimiting("ai_endpoint")]
public sealed class BookingReasonCheckController(BookingReasonCheckService service) : ControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Check(BookingReasonCheckRequest request, CancellationToken cancellationToken) =>
        Ok(ApiResponse<BookingReasonCheckResult>.Ok(await service.CheckAsync(request.Reason, cancellationToken)));
}
