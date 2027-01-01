using ClinicManagement.Application.AI;
using ClinicManagement.Application.Appointments.DTOs;
using ClinicManagement.Application.Common.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ClinicManagement.Api.Controllers;

/// <summary>Tells the assistant page whether questions can leave the clinic, so its privacy note never claims more than the server does.</summary>
[ApiController]
[Route("api/v1/assistant/data-use")]
[AllowAnonymous]
public sealed class AssistantDataUseController(IAiProviderConfigurationInspector provider) : ControllerBase
{
    [HttpGet]
    public IActionResult Get()
    {
        var snapshot = provider.GetSnapshot();
        var enabled = snapshot.IsEnabled && snapshot.KeyConfigured;
        return Ok(ApiResponse<AssistantDataUseDto>.Ok(new AssistantDataUseDto(enabled, enabled ? snapshot.ProviderName : null)));
    }
}
