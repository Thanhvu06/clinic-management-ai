using ClinicManagement.Application.Schedules.DTOs;

namespace ClinicManagement.Application.Schedules.Interfaces;

public interface IClinicClosedDayService
{
    Task<List<ClinicClosedDayDto>> GetAdminClosedDaysAsync(bool includePast = false, CancellationToken cancellationToken = default);
    Task<List<PublicClinicClosedDayDto>> GetPublicClosedDaysAsync(DateOnly? fromDate = null, DateOnly? toDate = null, CancellationToken cancellationToken = default);
    Task<List<ClosedDayAffectedAppointmentDto>> GetAffectedAppointmentsAsync(long closedDayId, CancellationToken cancellationToken = default);
    Task<CreateClinicClosedDaysResultDto> CreateClosedDaysAsync(CreateClinicClosedDaysRequest request, CancellationToken cancellationToken = default);
    Task DeleteClosedDayAsync(long id, CancellationToken cancellationToken = default);
}
