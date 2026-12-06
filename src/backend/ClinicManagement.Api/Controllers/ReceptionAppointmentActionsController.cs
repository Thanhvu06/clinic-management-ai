using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using ClinicManagement.Application.Appointments.DTOs.Reception;
using ClinicManagement.Application.Appointments.Interfaces;
using ClinicManagement.Application.Common.Constants;
using ClinicManagement.Application.Common.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ClinicManagement.Api.Controllers;

[ApiController]
[Route("api/v1/reception/appointments/{id:long}")]
[Authorize(Roles = RoleNames.Receptionist + "," + RoleNames.Admin)]
public class ReceptionAppointmentActionsController : ControllerBase
{
    private readonly IStaffAppointmentActionService _actions;

    public ReceptionAppointmentActionsController(IStaffAppointmentActionService actions)
    {
        _actions = actions;
    }

    [HttpGet("reassign-options")]
    public async Task<IActionResult> GetReassignOptions(long id, CancellationToken cancellationToken)
    {
        var result = await _actions.GetReassignOptionsAsync(id, cancellationToken);
        return Ok(ApiResponse<List<StaffReassignDoctorOptionDto>>.Ok(result));
    }

    [HttpGet("reschedule-options")]
    public async Task<IActionResult> GetRescheduleOptions(long id, [FromQuery] DateOnly date, [FromQuery] long? doctorId, CancellationToken cancellationToken)
    {
        var result = await _actions.GetRescheduleOptionsAsync(id, date, doctorId, cancellationToken);
        return Ok(ApiResponse<List<StaffRescheduleSlotDto>>.Ok(result));
    }

    [HttpPost("reassign")]
    public async Task<IActionResult> Reassign(long id, [FromBody] StaffReassignDoctorRequest request, CancellationToken cancellationToken)
    {
        await _actions.ReassignDoctorAsync(id, request, cancellationToken);
        return Ok(ApiResponse.Ok("Đã chuyển lịch hẹn sang bác sĩ khác."));
    }

    [HttpPost("reschedule")]
    public async Task<IActionResult> Reschedule(long id, [FromBody] StaffRescheduleAppointmentRequest request, CancellationToken cancellationToken)
    {
        await _actions.RescheduleAsync(id, request, cancellationToken);
        return Ok(ApiResponse.Ok("Đã đổi giờ lịch hẹn."));
    }

    [HttpPost("cancel")]
    public async Task<IActionResult> Cancel(long id, [FromBody] StaffCancelAppointmentRequest request, CancellationToken cancellationToken)
    {
        await _actions.CancelAsync(id, request, cancellationToken);
        return Ok(ApiResponse.Ok("Đã hủy lịch hẹn."));
    }
}
