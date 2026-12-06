using ClinicManagement.Application.Authentication.DTOs;

namespace ClinicManagement.Application.Authentication.Interfaces;

public interface IPasswordManagementService
{
    Task<AuthResponse> ChangePasswordAsync(Guid userId, ChangePasswordRequest request);
    Task AdminResetPasswordAsync(Guid adminUserId, Guid targetUserId, AdminResetPasswordRequest request);
}
