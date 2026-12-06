using ClinicManagement.Application.Authentication.DTOs;
using ClinicManagement.Application.Authentication.Interfaces;
using ClinicManagement.Application.Common.Constants;
using ClinicManagement.Application.Common.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ClinicManagement.Api.Controllers;

[ApiController]
[Route("api/v1/admin/users")]
[Authorize(Roles = RoleNames.Admin)]
public class AdminUserPasswordController : ControllerBase
{
    private readonly IPasswordManagementService _passwordService;
    private readonly ICurrentUserService _currentUserService;

    public AdminUserPasswordController(IPasswordManagementService passwordService, ICurrentUserService currentUserService)
    {
        _passwordService = passwordService;
        _currentUserService = currentUserService;
    }

    [HttpPost("{id:guid}/reset-password")]
    public async Task<IActionResult> ResetPassword(Guid id, [FromBody] AdminResetPasswordRequest request)
    {
        var adminId = _currentUserService.UserId;
        if (adminId == null)
            return Unauthorized(new ApiErrorResponse { ErrorCode = "UNAUTHORIZED", Message = "Chưa đăng nhập" });

        await _passwordService.AdminResetPasswordAsync(adminId.Value, id, request);
        return Ok(ApiResponse.Ok("Đặt lại mật khẩu thành công. Các phiên đăng nhập của tài khoản đã bị đăng xuất."));
    }
}
