using ClinicManagement.Application.Common.Constants;
using ClinicManagement.Application.Common.Models;
using ClinicManagement.Application.Schedules.DTOs;
using ClinicManagement.Application.Schedules.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ClinicManagement.Api.Controllers;

[ApiController]
[Route("api/v1/admin/closed-days")]
[Authorize(Roles = RoleNames.Admin)]
public class AdminClinicClosedDaysController : ControllerBase
{
    private readonly IClinicClosedDayService _closedDayService;

    public AdminClinicClosedDaysController(IClinicClosedDayService closedDayService)
    {
        _closedDayService = closedDayService;
    }

    [HttpGet]
    public async Task<IActionResult> GetClosedDays([FromQuery] bool includePast = false, CancellationToken cancellationToken = default)
    {
        var days = await _closedDayService.GetAdminClosedDaysAsync(includePast, cancellationToken);
        return Ok(ApiResponse<List<ClinicClosedDayDto>>.Ok(days));
    }

    [HttpGet("{id:long}/affected-appointments")]
    public async Task<IActionResult> GetAffectedAppointments(long id, CancellationToken cancellationToken = default)
    {
        var affected = await _closedDayService.GetAffectedAppointmentsAsync(id, cancellationToken);
        return Ok(ApiResponse<List<ClosedDayAffectedAppointmentDto>>.Ok(affected));
    }

    [HttpPost]
    public async Task<IActionResult> CreateClosedDays([FromBody] CreateClinicClosedDaysRequest request, CancellationToken cancellationToken = default)
    {
        var result = await _closedDayService.CreateClosedDaysAsync(request, cancellationToken);
        if (result.RequiresConfirmation)
            return Ok(ApiResponse<CreateClinicClosedDaysResultDto>.Ok(result, result.Message));

        return StatusCode(201, ApiResponse<CreateClinicClosedDaysResultDto>.Ok(result, result.Message));
    }

    [HttpDelete("{id:long}")]
    public async Task<IActionResult> DeleteClosedDay(long id, CancellationToken cancellationToken = default)
    {
        await _closedDayService.DeleteClosedDayAsync(id, cancellationToken);
        return Ok(ApiResponse.Ok("Đã xóa ngày nghỉ phòng khám."));
    }
}
