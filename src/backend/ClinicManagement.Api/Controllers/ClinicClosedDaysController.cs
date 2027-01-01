using ClinicManagement.Application.Common.Models;
using ClinicManagement.Application.Schedules.DTOs;
using ClinicManagement.Application.Schedules.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ClinicManagement.Api.Controllers;

[ApiController]
[Route("api/v1/clinic-closed-days")]
[AllowAnonymous]
public class ClinicClosedDaysController : ControllerBase
{
    private readonly IClinicClosedDayService _closedDayService;

    public ClinicClosedDaysController(IClinicClosedDayService closedDayService)
    {
        _closedDayService = closedDayService;
    }

    [HttpGet]
    public async Task<IActionResult> GetUpcomingClosedDays(
        [FromQuery] DateOnly? fromDate = null,
        [FromQuery] DateOnly? toDate = null,
        CancellationToken cancellationToken = default)
    {
        var days = await _closedDayService.GetPublicClosedDaysAsync(fromDate, toDate, cancellationToken);
        return Ok(ApiResponse<List<PublicClinicClosedDayDto>>.Ok(days));
    }
}
