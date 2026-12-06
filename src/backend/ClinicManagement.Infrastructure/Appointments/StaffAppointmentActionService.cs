using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ClinicManagement.Application.Appointments.DTOs.Reception;
using ClinicManagement.Application.Appointments.Interfaces;
using ClinicManagement.Application.Authentication.Interfaces;
using ClinicManagement.Application.Common.Exceptions;
using ClinicManagement.Application.Common.Interfaces;
using ClinicManagement.Domain.Entities;
using ClinicManagement.Domain.Enums;
using ClinicManagement.Infrastructure.Common;
using ClinicManagement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ClinicManagement.Infrastructure.Appointments;

public partial class StaffAppointmentActionService : IStaffAppointmentActionService
{
    private static readonly AppointmentStatus[] ActionableStatuses =
    [
        AppointmentStatus.Pending, AppointmentStatus.Confirmed,
        AppointmentStatus.PendingReschedule, AppointmentStatus.PendingCancellation
    ];

    private readonly AppDbContext _dbContext;
    private readonly ICurrentUserService _currentUser;
    private readonly IDateTimeProvider _clock;
    private readonly IFacilityAuthorizationService _facilityAuth;
    private readonly IAppointmentAvailabilityPolicy _availability;

    public StaffAppointmentActionService(AppDbContext dbContext, ICurrentUserService currentUser, IDateTimeProvider clock,
        IFacilityAuthorizationService facilityAuth, IAppointmentAvailabilityPolicy availability)
    {
        _dbContext = dbContext;
        _currentUser = currentUser;
        _clock = clock;
        _facilityAuth = facilityAuth;
        _availability = availability;
    }

    public async Task ReassignDoctorAsync(long appointmentId, StaffReassignDoctorRequest request, CancellationToken cancellationToken = default)
    {
        var userId = await AuthorizeAsync(appointmentId, cancellationToken);
        await StaffActionRetry.RunAsync(_dbContext, async () =>
        {
            await using var transaction = await _dbContext.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, cancellationToken);
            var appointment = await LoadActionableAsync(appointmentId, cancellationToken);
            if (request.TargetDoctorId == appointment.DoctorId)
                throw new BusinessException("INVALID_TARGET", "Vui lòng chọn bác sĩ khác với bác sĩ hiện tại.");
            var slotId = await _dbContext.AppointmentSlots.AsNoTracking()
                .Where(s => s.DoctorId == request.TargetDoctorId && s.SlotDate == appointment.AppointmentDate
                            && s.StartTime == appointment.StartTime && s.EndTime == appointment.EndTime)
                .Select(s => (long?)s.Id).FirstOrDefaultAsync(cancellationToken)
                ?? throw new BusinessException("DOCTOR_NOT_AVAILABLE", "Bác sĩ được chọn không có khung giờ trống trùng với lịch hẹn.");
            await MoveAsync(appointment, slotId, request.TargetDoctorId, userId, MoveKind.Reassign, request.Note, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }, cancellationToken);
    }

    public async Task RescheduleAsync(long appointmentId, StaffRescheduleAppointmentRequest request, CancellationToken cancellationToken = default)
    {
        var userId = await AuthorizeAsync(appointmentId, cancellationToken);
        await StaffActionRetry.RunAsync(_dbContext, async () =>
        {
            await using var transaction = await _dbContext.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, cancellationToken);
            var appointment = await LoadActionableAsync(appointmentId, cancellationToken);
            if (request.SlotId == appointment.AppointmentSlotId)
                throw new BusinessException("INVALID_TARGET", "Khung giờ mới phải khác khung giờ hiện tại.");
            var targetDoctorId = await _dbContext.AppointmentSlots.AsNoTracking().Where(s => s.Id == request.SlotId)
                .Select(s => (long?)s.DoctorId).FirstOrDefaultAsync(cancellationToken)
                ?? throw new NotFoundException("Khung giờ khám không tồn tại.");
            await MoveAsync(appointment, request.SlotId, targetDoctorId, userId, MoveKind.Reschedule, request.Note, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }, cancellationToken);
    }

    public async Task CancelAsync(long appointmentId, StaffCancelAppointmentRequest request, CancellationToken cancellationToken = default)
    {
        var reason = request.Reason?.Trim();
        if (string.IsNullOrEmpty(reason))
            throw new ValidationException("Reason", "Vui lòng nhập lý do hủy lịch.");
        var userId = await AuthorizeAsync(appointmentId, cancellationToken);
        await StaffActionRetry.RunAsync(_dbContext, async () =>
        {
            await using var transaction = await _dbContext.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, cancellationToken);
            var appointment = await LoadActionableAsync(appointmentId, cancellationToken);
            var oldStatus = appointment.Status;
            var closedRequest = await ClosePendingRequestsAsync(appointment, userId, cancellationToken) is not null;
            await _dbContext.AppointmentSlots.Where(s => s.Id == appointment.AppointmentSlotId)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.IsBooked, false), cancellationToken);
            appointment.Status = AppointmentStatus.Cancelled;

            AddHistory(appointment, AppointmentHistoryAction.Cancelled, oldStatus, userId,
                $"Nhân viên hủy lịch. Lý do: {reason}{ClosedRequestNote(closedRequest)}");
            UserActionAudit.Appointment(_dbContext, userId, UserActionAudit.CancelAppointment, appointment,
                $"Nhân viên hủy lịch hẹn (lý do: {reason})", _clock.UtcNow);
            await NotifyPatientAsync(appointment, "cancel", "Lịch khám đã bị hủy",
                $"Lịch khám #{appointment.DisplayCode} ngày {appointment.AppointmentDate:dd/MM/yyyy} ({appointment.StartTime:HH\\:mm}) đã được phòng khám hủy. Lý do: {reason}. Vui lòng đặt lịch mới nếu cần.",
                cancellationToken);
            await NotifyDoctorAsync(appointment, appointment.DoctorId, "cancel", "Lịch khám đã hủy", cancellationToken);

            await _dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }, cancellationToken);
    }

    private enum MoveKind { Reassign, Reschedule }

    private async Task MoveAsync(Appointment appointment, long slotId, long targetDoctorId, Guid userId, MoveKind kind, string? note, CancellationToken cancellationToken)
    {
        var evaluation = await _availability.EvaluateSlotAvailabilityAsync(new SlotAvailabilityRequest
        {
            SlotId = slotId, DoctorId = targetDoctorId, SpecialtyId = appointment.SpecialtyId
        }, cancellationToken);
        if (!evaluation.IsAvailable)
        {
            var message = evaluation.FailureReason ?? "Khung giờ không khả dụng.";
            if (evaluation.ReasonCode == "SLOT_ALREADY_BOOKED") throw new ConflictException("TARGET_SLOT_ALREADY_BOOKED", message);
            throw new BusinessException(evaluation.ReasonCode == "DOCTOR_ON_LEAVE" ? "DOCTOR_NOT_AVAILABLE" : evaluation.ReasonCode ?? "SLOT_NOT_AVAILABLE", message);
        }
        if (targetDoctorId != appointment.DoctorId && !await WorksAtFacilityAsync(targetDoctorId, appointment, cancellationToken))
            throw new BusinessException("DOCTOR_NOT_AVAILABLE", "Bác sĩ được chọn không làm việc tại cơ sở của lịch hẹn.");
        var slot = await _dbContext.AppointmentSlots.AsNoTracking().FirstAsync(s => s.Id == slotId, cancellationToken);
        if (await HasPatientConflictAsync(appointment, slot.SlotDate, slot.StartTime, slot.EndTime, cancellationToken))
            throw new ConflictException("PATIENT_TIME_CONFLICT", "Bệnh nhân đã có lịch khám khác trong khung giờ này.");

        var booked = await _dbContext.AppointmentSlots.Where(s => s.Id == slotId && !s.IsBooked)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.IsBooked, true), cancellationToken);
        if (booked == 0)
            throw new ConflictException("TARGET_SLOT_ALREADY_BOOKED", "Khung giờ vừa được đặt bởi người khác, vui lòng chọn khung khác.");
        await _dbContext.AppointmentSlots.Where(s => s.Id == appointment.AppointmentSlotId)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.IsBooked, false), cancellationToken);

        var oldStatus = appointment.Status;
        var oldDoctorId = appointment.DoctorId;
        var oldTime = $"{appointment.AppointmentDate:dd/MM/yyyy} {appointment.StartTime:HH\\:mm}";
        var closedRequest = await ClosePendingRequestsAsync(appointment, userId, cancellationToken);
        appointment.Status = closedRequest?.OriginalAppointmentStatus
            ?? (oldStatus is AppointmentStatus.PendingReschedule or AppointmentStatus.PendingCancellation ? AppointmentStatus.Confirmed : oldStatus);
        appointment.DoctorId = targetDoctorId;
        appointment.AppointmentSlotId = slot.Id;
        appointment.AppointmentDate = slot.SlotDate;
        appointment.StartTime = slot.StartTime;
        appointment.EndTime = slot.EndTime;

        var doctorName = evaluation.DoctorName ?? "bác sĩ mới";
        var newTime = $"{slot.SlotDate:dd/MM/yyyy} ({slot.StartTime:HH\\:mm} - {slot.EndTime:HH\\:mm})";
        var changeText = targetDoctorId == oldDoctorId
            ? $"đổi lịch từ {oldTime} sang {newTime}"
            : $"chuyển sang bác sĩ {doctorName}, {newTime}";
        var userNote = string.IsNullOrWhiteSpace(note) ? string.Empty : $". Ghi chú: {note.Trim()}";
        AddHistory(appointment, AppointmentHistoryAction.Rescheduled, oldStatus, userId,
            $"Nhân viên {changeText}{userNote}{ClosedRequestNote(closedRequest is not null)}");
        UserActionAudit.Appointment(_dbContext, userId,
            kind == MoveKind.Reassign ? UserActionAudit.ReassignAppointmentDoctor : UserActionAudit.RescheduleAppointment,
            appointment, $"Nhân viên {changeText} cho lịch hẹn", _clock.UtcNow);
        await NotifyPatientAsync(appointment, kind == MoveKind.Reassign ? "reassign" : "reschedule",
            kind == MoveKind.Reassign ? "Lịch khám được chuyển bác sĩ" : "Lịch khám đã đổi giờ",
            $"Lịch khám #{appointment.DisplayCode} đã được phòng khám điều chỉnh: {changeText}.", cancellationToken);
        await NotifyDoctorAsync(appointment, targetDoctorId, kind == MoveKind.Reassign ? "reassign" : "reschedule",
            kind == MoveKind.Reassign ? "Bạn được phân công thêm lịch khám" : "Lịch khám đã đổi giờ", cancellationToken);

        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    private async Task<Guid> AuthorizeAsync(long appointmentId, CancellationToken cancellationToken)
    {
        var userId = _currentUser.UserId is { } id && id != Guid.Empty ? id : throw new UnauthorizedException("Chưa đăng nhập.");
        var facilityId = await _dbContext.Appointments.AsNoTracking().Where(a => a.Id == appointmentId)
            .Select(a => new { a.FacilityId }).FirstOrDefaultAsync(cancellationToken)
            ?? throw new NotFoundException("Lịch hẹn không tồn tại.");
        if (facilityId.FacilityId.HasValue)
            await _facilityAuth.ValidateAppointmentAccessAsync(userId, appointmentId, cancellationToken);
        return userId;
    }

    private async Task<Appointment> LoadActionableAsync(long appointmentId, CancellationToken cancellationToken)
    {
        var appointment = await _dbContext.Appointments.FirstOrDefaultAsync(a => a.Id == appointmentId, cancellationToken)
            ?? throw new NotFoundException("Lịch hẹn không tồn tại.");
        if (!ActionableStatuses.Contains(appointment.Status))
            throw new ConflictException("APPOINTMENT_NOT_ACTIONABLE", "Lịch hẹn đã được tiếp nhận, hoàn tất hoặc hủy nên không thể xử lý tại đây.");
        if (appointment.AppointmentDate.ToDateTime(appointment.StartTime) <= _clock.VietnamNow)
            throw new BusinessException("APPOINTMENT_TIME_PASSED", "Giờ khám của lịch hẹn đã qua, không thể xử lý tại đây.");
        return appointment;
    }

    private async Task<AppointmentChangeRequest?> ClosePendingRequestsAsync(Appointment appointment, Guid userId, CancellationToken cancellationToken)
    {
        var pending = await _dbContext.AppointmentChangeRequests
            .Where(r => r.AppointmentId == appointment.Id && r.Status == AppointmentChangeRequestStatus.Pending)
            .OrderByDescending(r => r.CreatedAt).ToListAsync(cancellationToken);
        foreach (var request in pending)
        {
            request.Status = AppointmentChangeRequestStatus.Expired;
            request.ProcessedByUserId = userId;
            request.ProcessedAt = _clock.UtcNow;
        }
        return pending.FirstOrDefault();
    }

    private static string ClosedRequestNote(bool closed) =>
        closed ? ". Yêu cầu đổi/hủy đang chờ của bệnh nhân đã hết hiệu lực." : string.Empty;

    private void AddHistory(Appointment appointment, AppointmentHistoryAction action, AppointmentStatus oldStatus, Guid userId, string note) =>
        _dbContext.AppointmentHistories.Add(new AppointmentHistory
        {
            AppointmentId = appointment.Id, Action = action, OldStatus = oldStatus, NewStatus = appointment.Status,
            Note = note, PerformedByUserId = userId, CreatedAt = _clock.UtcNow
        });

    private async Task NotifyPatientAsync(Appointment appointment, string kind, string title, string message, CancellationToken cancellationToken)
    {
        var patientUserId = await _dbContext.Patients.Where(p => p.Id == appointment.PatientId)
            .Select(p => p.UserId).FirstOrDefaultAsync(cancellationToken);
        if (patientUserId is not { } recipient || recipient == Guid.Empty) return;
        _dbContext.Notifications.Add(new Notification
        {
            UserId = recipient, Type = NotificationType.Appointment, Title = title, Message = message,
            Route = "/patient/appointments", RelatedEntityType = nameof(Appointment), RelatedEntityId = appointment.Id.ToString(),
            DedupeKey = $"appt_staff_{kind}_{appointment.Id}_{Guid.NewGuid():N}", CreatedAtUtc = _clock.UtcNow
        });
    }

    private async Task NotifyDoctorAsync(Appointment appointment, long doctorId, string kind, string title, CancellationToken cancellationToken)
    {
        var recipient = await (from doctor in _dbContext.Doctors
                               join user in _dbContext.Users on doctor.UserId equals user.Id
                               where doctor.Id == doctorId && user.IsActive
                               select (Guid?)user.Id).FirstOrDefaultAsync(cancellationToken);
        if (!recipient.HasValue) return;
        _dbContext.Notifications.Add(new Notification
        {
            UserId = recipient.Value, Type = NotificationType.Appointment, Title = title,
            Message = $"{title}: #{appointment.DisplayCode} ngày {appointment.AppointmentDate:dd/MM/yyyy} ({appointment.StartTime:HH\\:mm}).",
            Route = $"/doctor/appointments/{appointment.Id}", RelatedEntityType = nameof(Appointment), RelatedEntityId = appointment.Id.ToString(),
            DedupeKey = $"appt_staff_doctor_{kind}_{appointment.Id}_{Guid.NewGuid():N}", CreatedAtUtc = _clock.UtcNow
        });
    }
}
