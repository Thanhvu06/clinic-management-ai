using ClinicManagement.Application.Authentication.DTOs;
using ClinicManagement.Application.Authentication.Interfaces;
using ClinicManagement.Application.Common.Exceptions;
using ClinicManagement.Application.Common.Interfaces;
using ClinicManagement.Domain.Entities;
using ClinicManagement.Infrastructure.Common;
using ClinicManagement.Infrastructure.Identity;
using ClinicManagement.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;

namespace ClinicManagement.Infrastructure.Authentication;

public class PasswordManagementService : IPasswordManagementService
{
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly AppDbContext _dbContext;
    private readonly IAuthenticationService _authService;
    private readonly IDateTimeProvider _clock;

    public PasswordManagementService(UserManager<ApplicationUser> userManager, AppDbContext dbContext,
        IAuthenticationService authService, IDateTimeProvider clock)
    {
        _userManager = userManager;
        _dbContext = dbContext;
        _authService = authService;
        _clock = clock;
    }

    public async Task<AuthResponse> ChangePasswordAsync(Guid userId, ChangePasswordRequest request)
    {
        var user = await _userManager.FindByIdAsync(userId.ToString());
        if (user is not { IsActive: true })
            throw new UnauthorizedException("Tài khoản không tồn tại hoặc đã bị khóa.");

        if (!await _userManager.CheckPasswordAsync(user, request.CurrentPassword ?? string.Empty))
            throw new BusinessException("INVALID_CURRENT_PASSWORD", "Mật khẩu hiện tại không đúng.");

        RequireConfirmation(request.NewPassword, request.ConfirmPassword);
        if (request.NewPassword == request.CurrentPassword)
            throw new BusinessException("PASSWORD_UNCHANGED", "Mật khẩu mới phải khác mật khẩu hiện tại.");

        var result = await _userManager.ChangePasswordAsync(user, request.CurrentPassword!, request.NewPassword);
        ThrowIfFailed(result);

        Audit(userId, UserActionAudit.ChangePassword, user, "Người dùng tự đổi mật khẩu tài khoản");
        await _dbContext.SaveChangesAsync();

        return await _authService.IssueTokenAsync(user.Id);
    }

    public async Task AdminResetPasswordAsync(Guid adminUserId, Guid targetUserId, AdminResetPasswordRequest request)
    {
        if (adminUserId == targetUserId)
            throw new BusinessException("CANNOT_RESET_OWN_PASSWORD", "Không thể tự đặt lại mật khẩu của chính mình. Hãy dùng chức năng Đổi mật khẩu.");

        var user = await _userManager.FindByIdAsync(targetUserId.ToString())
            ?? throw new NotFoundException("Tài khoản không tồn tại.");

        if (request.ConfirmPassword is not null)
            RequireConfirmation(request.NewPassword, request.ConfirmPassword);

        var token = await _userManager.GeneratePasswordResetTokenAsync(user);
        var result = await _userManager.ResetPasswordAsync(user, token, request.NewPassword);
        ThrowIfFailed(result);

        Audit(adminUserId, UserActionAudit.AdminResetPassword, user, $"Quản trị đặt lại mật khẩu cho tài khoản {user.Email}");
        await _dbContext.SaveChangesAsync();
    }

    private static void RequireConfirmation(string newPassword, string? confirmPassword)
    {
        if (!string.Equals(newPassword, confirmPassword, StringComparison.Ordinal))
            throw new BusinessException("PASSWORD_CONFIRMATION_MISMATCH", "Mật khẩu xác nhận không khớp với mật khẩu mới.");
    }

    private static void ThrowIfFailed(IdentityResult result)
    {
        if (!result.Succeeded)
            throw new BusinessException("INVALID_NEW_PASSWORD", string.Join(" ", result.Errors.Select(IdentityErrorMessages.ToVietnamese)));
    }

    private void Audit(Guid actorId, string action, ApplicationUser target, string description) =>
        _dbContext.SystemAuditLogs.Add(new SystemAuditLog
        {
            UserId = actorId,
            Action = action,
            EntityName = "User",
            EntityId = target.Id.ToString(),
            Description = description,
            CreatedAt = _clock.UtcNow
        });
}
