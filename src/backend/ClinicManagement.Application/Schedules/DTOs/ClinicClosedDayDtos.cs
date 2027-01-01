using ClinicManagement.Application.Leaves.DTOs;

namespace ClinicManagement.Application.Schedules.DTOs;

public class ClinicClosedDayDto
{
    public long Id { get; set; }
    public DateOnly ClosedDate { get; set; }
    public string Reason { get; set; } = string.Empty;
    public Guid CreatedByUserId { get; set; }
    public string CreatedByName { get; set; } = string.Empty;
    public DateTime CreatedAtUtc { get; set; }
    public int AffectedAppointmentsCount { get; set; }
}

public class PublicClinicClosedDayDto
{
    public DateOnly ClosedDate { get; set; }
    public string Reason { get; set; } = string.Empty;
}

public class CreateClinicClosedDayItem
{
    public DateOnly ClosedDate { get; set; }
    public string Reason { get; set; } = string.Empty;
}

public class CreateClinicClosedDaysRequest
{
    public DateOnly? FromDate { get; set; }
    public DateOnly? ToDate { get; set; }
    public string? Reason { get; set; }
    public List<CreateClinicClosedDayItem>? Items { get; set; }
    public bool ConfirmAffectedAppointments { get; set; }
}

public class ClosedDayAffectedAppointmentDto : AffectedAppointmentDto
{
    public string DoctorName { get; set; } = string.Empty;
    public string SpecialtyName { get; set; } = string.Empty;
}

public class CreateClinicClosedDaysResultDto
{
    public bool Saved { get; set; }
    public bool RequiresConfirmation { get; set; }
    public int AffectedAppointmentsCount { get; set; }
    public List<ClosedDayAffectedAppointmentDto> AffectedAppointments { get; set; } = new();
    public List<ClinicClosedDayDto> CreatedDays { get; set; } = new();
    public string? Message { get; set; }
}
