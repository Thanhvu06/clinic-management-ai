using ClinicManagement.Application.Common.Constants;
using ClinicManagement.Application.Common.Models;
using ClinicManagement.Application.Notifications.DTOs;
using ClinicManagement.Application.Notifications.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ClinicManagement.Api.Controllers;

[ApiController]
[Route("api/v1/notifications/tasks")]
[Authorize(Roles = RoleNames.Receptionist + "," + RoleNames.Doctor + "," + RoleNames.Admin)]
public sealed class WorkReminderController(IWorkReminderService reminders) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken ct)
    {
        var role = User.IsInRole(RoleNames.Admin) ? RoleNames.Admin :
            User.IsInRole(RoleNames.Receptionist) ? RoleNames.Receptionist : RoleNames.Doctor;
        return Ok(ApiResponse<IReadOnlyList<WorkReminder>>.Ok(await reminders.GetAsync(role, ct)));
    }
}
