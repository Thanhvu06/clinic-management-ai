using ClinicManagement.Application.Authentication.DTOs;
using ClinicManagement.Application.Authentication.Interfaces;
using ClinicManagement.Application.Common.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace ClinicManagement.Api.Controllers;

[ApiController]
[Route("api/v1/auth")]
public class AuthController : ControllerBase
{
    private readonly IAuthenticationService _authService;
    private readonly ICurrentUserService _currentUserService;
    private readonly IPasswordManagementService _passwordService;

    public AuthController(IAuthenticationService authService, ICurrentUserService currentUserService, IPasswordManagementService passwordService)
    {
        _authService = authService;
        _currentUserService = currentUserService;
        _passwordService = passwordService;
    }

    [HttpPost("register")]
    [EnableRateLimiting("AuthPolicy")]
    public async Task<IActionResult> Register([FromBody] RegisterRequest request)
    {
        await _authService.RegisterPatientAsync(request);
        return Created("", ApiResponse.Ok("Đăng ký thành công"));
    }

    [HttpPost("login")]
    [EnableRateLimiting("AuthPolicy")]
    public async Task<IActionResult> Login([FromBody] LoginRequest request)
    {
        var response = await _authService.LoginAsync(request);
        return Ok(ApiResponse<AuthResponse>.Ok(response, "Đăng nhập thành công"));
    }

    [Authorize]
    [HttpGet("me")]
    public async Task<IActionResult> GetCurrentUser()
    {
        var userId = _currentUserService.UserId;
        if (userId == null)
            return Unauthorized(new ApiErrorResponse { ErrorCode = "UNAUTHORIZED", Message = "Chưa đăng nhập" });

        var user = await _authService.GetCurrentUserAsync(userId.Value);
        return Ok(ApiResponse<UserDto>.Ok(user, "Thao tác thành công"));
    }

    [Authorize]
    [HttpPost("change-password")]
    [EnableRateLimiting("AuthPolicy")]
    public async Task<IActionResult> ChangePassword([FromBody] ChangePasswordRequest request)
    {
        var userId = _currentUserService.UserId;
        if (userId == null)
            return Unauthorized(new ApiErrorResponse { ErrorCode = "UNAUTHORIZED", Message = "Chưa đăng nhập" });

        var session = await _passwordService.ChangePasswordAsync(userId.Value, request);
        return Ok(ApiResponse<AuthResponse>.Ok(session, "Đổi mật khẩu thành công. Các phiên đăng nhập khác đã bị đăng xuất."));
    }

    [Authorize]
    [HttpPost("logout")]
    public IActionResult Logout()
    {
        return Ok(ApiResponse.Ok("Thao tác thành công"));
    }

    [HttpPost("forgot-password")]
    [EnableRateLimiting("AuthPolicy")]
    public async Task<IActionResult> ForgotPassword([FromBody] ForgotPasswordRequest request)
    {
        await _authService.ForgotPasswordAsync(request);
        return Ok(ApiResponse.Ok("Nếu email tồn tại, hướng dẫn đặt lại mật khẩu đã được gửi"));
    }

    [HttpPost("reset-password")]
    [EnableRateLimiting("AuthPolicy")]
    public async Task<IActionResult> ResetPassword([FromBody] ResetPasswordRequest request)
    {
        await _authService.ResetPasswordAsync(request);
        return Ok(ApiResponse.Ok("Đặt lại mật khẩu thành công. Bạn có thể đăng nhập bằng mật khẩu mới."));
    }
}
