using System;
using System.ComponentModel.DataAnnotations;

namespace ClinicManagement.Application.Appointments.DTOs.Reception;

public sealed class StaffReassignDoctorRequest
{
    [Range(1, long.MaxValue)]
    public long TargetDoctorId { get; set; }

    [MaxLength(500)]
    public string? Note { get; set; }
}

public sealed class StaffRescheduleAppointmentRequest
{
    [Range(1, long.MaxValue)]
    public long SlotId { get; set; }

    [MaxLength(500)]
    public string? Note { get; set; }
}

public sealed class StaffCancelAppointmentRequest
{
    [MaxLength(500)]
    public string? Reason { get; set; }
}

public sealed class StaffReassignDoctorOptionDto
{
    public long DoctorId { get; set; }
    public string DoctorName { get; set; } = string.Empty;
    public string? AcademicTitle { get; set; }
    public long SlotId { get; set; }
}

public sealed class StaffRescheduleSlotDto
{
    public long SlotId { get; set; }
    public long DoctorId { get; set; }
    public string DoctorName { get; set; } = string.Empty;
    public DateOnly SlotDate { get; set; }
    public TimeOnly StartTime { get; set; }
    public TimeOnly EndTime { get; set; }
}
