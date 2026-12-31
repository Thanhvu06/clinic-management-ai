using System.ComponentModel.DataAnnotations;

namespace ClinicManagement.Application.Appointments.DTOs;

public sealed class BookingReasonCheckRequest
{
    // Over-long text is answered with INVALID_REASON; this only bounds what the safety layer has to read.
    [Required(ErrorMessage = "Vui lòng nhập lý do khám."), MaxLength(2000, ErrorMessage = "Lý do khám quá dài.")]
    public string Reason { get; set; } = string.Empty;
}

public sealed record BookingReasonCheckResult(bool Allowed, string? Code = null, string? Message = null);

public sealed record AssistantDataUseDto(bool ExternalProviderEnabled, string? ExternalProviderName);
