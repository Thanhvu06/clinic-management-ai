using ClinicManagement.Application.Appointments.DTOs.Doctor;
using ClinicManagement.Application.Appointments.DTOs.Revisit;
using ClinicManagement.Application.Common.Exceptions;
using ClinicManagement.Application.Schedules;
using ClinicManagement.Domain.Entities;
using ClinicManagement.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace ClinicManagement.Infrastructure.Appointments;

public partial class DoctorAppointmentService
{
    public async Task<RevisitRequestDto> CreateRevisitRequestAsync(long appointmentId, CreateRevisitRequestDto request)
    {
        var doctor = await GetCurrentDoctorAsync();
        var userId = GetUserId();

        using var transaction = await _dbContext.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        try
        {
            var appointment = await _dbContext.Appointments
                .FirstOrDefaultAsync(a => a.Id == appointmentId && a.DoctorId == doctor.Id);

            if (appointment == null) throw new NotFoundException("Lịch hẹn không tồn tại hoặc không thuộc quyền quản lý.");

            if (appointment.Status != AppointmentStatus.Completed)
                throw new BusinessException("INVALID_STATE", "Chỉ có thể tạo đề xuất tái khám cho lịch hẹn đã hoàn thành.");

            if (request.SuggestedDate <= _dateTimeProvider.VietnamToday)
                throw new BusinessException("INVALID_DATE", "Ngày hẹn tái khám phải sau ngày hôm nay.");

            var closedDay = await _dbContext.ClinicClosedDays.AsNoTracking()
                .FirstOrDefaultAsync(c => c.ClosedDate == request.SuggestedDate);
            if (closedDay != null)
                throw new BusinessException(
                    ClinicClosedDayMessages.ErrorCode,
                    ClinicClosedDayMessages.BookingBlocked(closedDay.ClosedDate, closedDay.Reason));

            if (!_dbContext.OperatingHours.IsOpen(request.SuggestedDate))
                throw new BusinessException("INVALID_DATE", "Không thể đề xuất tái khám vào Chủ nhật vì phòng khám không làm việc.");

            var existingPending = await _dbContext.RevisitRequests
                .AnyAsync(r => r.AppointmentId == appointment.Id && r.Status == RevisitRequestStatus.PendingPatientResponse);
            if (existingPending)
                throw new BusinessException("REQUEST_EXISTS", "Đã có đề xuất tái khám đang chờ phản hồi cho lịch hẹn này.");

            var revisitReq = new RevisitRequest
            {
                AppointmentId = appointment.Id,
                PatientId = appointment.PatientId,
                DoctorId = doctor.Id,
                SuggestedDate = request.SuggestedDate,
                Note = request.Note,
                Status = RevisitRequestStatus.PendingPatientResponse
            };

            _dbContext.RevisitRequests.Add(revisitReq);
            await _dbContext.SaveChangesAsync(); // Generate the real ID before building notification links and dedupe keys.

            _dbContext.AppointmentHistories.Add(new AppointmentHistory
            {
                AppointmentId = appointment.Id,
                Action = AppointmentHistoryAction.RevisitCreated,
                OldStatus = appointment.Status,
                NewStatus = appointment.Status,
                Note = $"Bác sĩ tạo đề xuất tái khám ngày {request.SuggestedDate:yyyy-MM-dd}",
                PerformedByUserId = userId,
                CreatedAt = DateTime.UtcNow
            });

            var patientUserId = await _dbContext.Patients
                .Where(p => p.Id == appointment.PatientId)
                .Select(p => p.UserId)
                .FirstOrDefaultAsync();

            if (patientUserId.HasValue && patientUserId.Value != Guid.Empty)
            {
                _dbContext.Notifications.Add(new Notification
                {
                    UserId = patientUserId.Value,
                    Type = NotificationType.Revisit,
                    Title = "Đề xuất tái khám mới",
                    Message = $"Bác sĩ đã gửi đề xuất tái khám sau buổi khám #{appointment.DisplayCode}. Vui lòng xác nhận lịch tái khám.",
                    Route = "/patient/revisit",
                    RelatedEntityType = "RevisitRequest",
                    RelatedEntityId = revisitReq.Id.ToString(),
                    DedupeKey = $"revisit_req_{revisitReq.Id}",
                    IsRead = false,
                    CreatedAtUtc = DateTime.UtcNow
                });
            }

            await _dbContext.SaveChangesAsync();
            await transaction.CommitAsync();

            return new RevisitRequestDto
            {
                Id = revisitReq.Id,
                AppointmentId = revisitReq.AppointmentId,
                PatientId = revisitReq.PatientId,
                DoctorId = revisitReq.DoctorId,
                SpecialtyId = appointment.SpecialtyId,
                SuggestedDate = revisitReq.SuggestedDate,
                Note = revisitReq.Note,
                Status = revisitReq.Status.ToString()
            };
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }
}
