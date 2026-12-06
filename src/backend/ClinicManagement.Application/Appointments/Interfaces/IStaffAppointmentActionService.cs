using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using ClinicManagement.Application.Appointments.DTOs.Reception;

namespace ClinicManagement.Application.Appointments.Interfaces;

public interface IStaffAppointmentActionService
{
    Task<List<StaffReassignDoctorOptionDto>> GetReassignOptionsAsync(long appointmentId, CancellationToken cancellationToken = default);
    Task<List<StaffRescheduleSlotDto>> GetRescheduleOptionsAsync(long appointmentId, DateOnly date, long? doctorId, CancellationToken cancellationToken = default);
    Task ReassignDoctorAsync(long appointmentId, StaffReassignDoctorRequest request, CancellationToken cancellationToken = default);
    Task RescheduleAsync(long appointmentId, StaffRescheduleAppointmentRequest request, CancellationToken cancellationToken = default);
    Task CancelAsync(long appointmentId, StaffCancelAppointmentRequest request, CancellationToken cancellationToken = default);
}
