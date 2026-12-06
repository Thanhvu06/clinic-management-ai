using System;
using System.Linq;
using System.Threading.Tasks;
using ClinicManagement.Application.Common.Exceptions;
using ClinicManagement.Application.Common.Interfaces;
using ClinicManagement.Application.Common.Models;
using ClinicManagement.Application.Leaves.DTOs;
using ClinicManagement.Application.Leaves.Interfaces;
using ClinicManagement.Domain.Enums;
using ClinicManagement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using ClinicManagement.Domain.Entities;
using ClinicManagement.Application.Authentication.Interfaces;
using ClinicManagement.Infrastructure.Common;

namespace ClinicManagement.Infrastructure.Leaves;

public class AdminLeaveService : IAdminLeaveService
{
    private readonly AppDbContext _dbContext;
    private readonly IDateTimeProvider _dateTimeProvider;
    private readonly ICurrentUserService _currentUser;

    public AdminLeaveService(AppDbContext dbContext, IDateTimeProvider dateTimeProvider, ICurrentUserService currentUser)
    {
        _dbContext = dbContext;
        _dateTimeProvider = dateTimeProvider;
        _currentUser = currentUser;
    }

    private void RecordLeaveAudit(string action, DoctorLeaveRequest leave, string description) =>
        UserActionAudit.Record(_dbContext, _currentUser.UserId, action, nameof(DoctorLeaveRequest), leave.Id,
            $"{description} NP{leave.Id} ({leave.StartDateTime:dd/MM/yyyy HH:mm} - {leave.EndDateTime:dd/MM/yyyy HH:mm})", _dateTimeProvider.UtcNow);

    public async Task<PagedResult<AdminLeaveRequestDto>> GetLeaveRequestsAsync(long? doctorId, string? status, int page, int pageSize)
    {
        page = Math.Max(1, page);
        pageSize = pageSize < 1 ? 10 : Math.Min(pageSize, 100);
        var query = from l in _dbContext.DoctorLeaveRequests
                    join d in _dbContext.Doctors on l.DoctorId equals d.Id
                    join u in _dbContext.Users on d.UserId equals u.Id
                    select new { l, u.FullName };

        if (doctorId.HasValue)
        {
            query = query.Where(x => x.l.DoctorId == doctorId.Value);
        }

        if (!string.IsNullOrEmpty(status) && Enum.TryParse<DoctorLeaveRequestStatus>(status, true, out var parsedStatus))
        {
            query = query.Where(x => x.l.Status == parsedStatus);
        }

        query = query.OrderByDescending(x => x.l.StartDateTime);

        var totalItems = await query.CountAsync();
        var items = await query.Skip((page - 1) * pageSize).Take(pageSize).ToListAsync();

        var pending = items.Where(x => x.l.Status == DoctorLeaveRequestStatus.Pending).Select(x => x.l).ToList();
        var counts = await GetAffectedCountsAsync(pending);
        var dtos = items.Select(x => ToDto(x.l, x.FullName, counts.GetValueOrDefault(x.l.Id))).ToList();

        return new PagedResult<AdminLeaveRequestDto>(dtos, totalItems, page, pageSize);
    }

    public async Task<AdminLeaveRequestDto> GetLeaveRequestByIdAsync(long id)
    {
        var item = await (from l in _dbContext.DoctorLeaveRequests
                          join d in _dbContext.Doctors on l.DoctorId equals d.Id
                          join u in _dbContext.Users on d.UserId equals u.Id
                          where l.Id == id
                          select new { l, u.FullName }).FirstOrDefaultAsync();

        if (item == null) throw new NotFoundException("Yêu cầu không tồn tại.");

        var affected = item.l.Status == DoctorLeaveRequestStatus.Pending
            ? await GetAffectedAppointmentsAsync(item.l)
            : [];
        var result = ToDto(item.l, item.FullName, affected.Count);
        result.AffectedAppointments = affected;
        return result;
    }

    private static AdminLeaveRequestDto ToDto(DoctorLeaveRequest leave, string doctorName, int affectedCount) => new()
    {
        Id = leave.Id,
        DoctorId = leave.DoctorId,
        DoctorName = doctorName,
        StartDateTime = leave.StartDateTime,
        EndDateTime = leave.EndDateTime,
        Reason = leave.Reason,
        Status = leave.Status.ToString(),
        AdminNote = leave.AdminNote,
        AffectedAppointmentsCount = affectedCount
    };

    private IQueryable<Appointment> FindCandidateAppointments(long[] doctorIds, DateTime start, DateTime end)
    {
        var firstDate = DateOnly.FromDateTime(start);
        var lastDate = DateOnly.FromDateTime(end);
        return _dbContext.Appointments.AsNoTracking().Where(a => doctorIds.Contains(a.DoctorId)
            && AppointmentStatusExtensions.HoldingSlotStatuses.Contains(a.Status)
            && a.AppointmentDate >= firstDate
            && a.AppointmentDate <= lastDate);
    }

    private static bool OverlapsLeave(DateOnly date, TimeOnly start, TimeOnly end, DoctorLeaveRequest leave) =>
        date.ToDateTime(start) < leave.EndDateTime && date.ToDateTime(end) > leave.StartDateTime;

    private async Task<Dictionary<long, int>> GetAffectedCountsAsync(List<DoctorLeaveRequest> pending)
    {
        if (pending.Count == 0)
            return new();

        var doctorIds = pending.Select(leave => leave.DoctorId).Distinct().ToArray();
        var candidates = await FindCandidateAppointments(doctorIds, pending.Min(leave => leave.StartDateTime), pending.Max(leave => leave.EndDateTime))
            .Select(a => new { a.DoctorId, a.AppointmentDate, a.StartTime, a.EndTime })
            .ToListAsync();
        var byDoctor = candidates.ToLookup(a => a.DoctorId);
        return pending.ToDictionary(leave => leave.Id, leave => byDoctor[leave.DoctorId]
            .Count(a => OverlapsLeave(a.AppointmentDate, a.StartTime, a.EndTime, leave)));
    }

    private async Task<List<AffectedAppointmentDto>> GetAffectedAppointmentsAsync(DoctorLeaveRequest leave)
    {
        var candidates = await (from a in FindCandidateAppointments([leave.DoctorId], leave.StartDateTime, leave.EndDateTime)
                                join u in _dbContext.Users on a.Patient.UserId equals u.Id into users
                                from user in users.DefaultIfEmpty()
                                select new AffectedAppointmentDto
                                {
                                    Id = a.Id,
                                    AppointmentCode = a.ShortCode ?? a.AppointmentCode,
                                    PatientName = user != null ? user.FullName : a.Patient.FullName ?? "Bệnh nhân",
                                    Date = a.AppointmentDate,
                                    StartTime = a.StartTime,
                                    EndTime = a.EndTime,
                                    Status = a.Status.ToString(),
                                    HasPendingChangeRequest = a.ChangeRequests.Any(r => r.Status == AppointmentChangeRequestStatus.Pending)
                                }).ToListAsync();

        return candidates.Where(a => OverlapsLeave(a.Date, a.StartTime, a.EndTime, leave))
            .OrderBy(a => a.AppointmentCode).ToList();
    }

    public async Task ApproveLeaveRequestAsync(long id, AdminProcessLeaveRequestDto request)
    {
        // Using Serializable isolation to avoid race conditions with Appointment creation
        using var transaction = await _dbContext.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        try
        {
            var leave = await _dbContext.DoctorLeaveRequests.FirstOrDefaultAsync(l => l.Id == id);
            if (leave == null) throw new NotFoundException("Yêu cầu không tồn tại.");

            if (leave.Status != DoctorLeaveRequestStatus.Pending)
                throw new BusinessException("INVALID_STATE", "Chỉ có thể duyệt yêu cầu đang chờ duyệt.");

            if (leave.StartDateTime < _dateTimeProvider.VietnamNow)
                throw new BusinessException("INVALID_TIME", "Thời gian bắt đầu đã qua, không thể duyệt.");

            var overlap = await _dbContext.DoctorLeaveRequests.AnyAsync(l => 
                l.Id != leave.Id &&
                l.DoctorId == leave.DoctorId &&
                l.Status == DoctorLeaveRequestStatus.Approved &&
                leave.StartDateTime < l.EndDateTime && leave.EndDateTime > l.StartDateTime);

            if (overlap)
                throw new BusinessException("LEAVE_OVERLAP", "Bác sĩ đã có lịch nghỉ được duyệt trong thời gian này.");

            var affectedAppointments = await GetAffectedAppointmentsAsync(leave);
            if (affectedAppointments.Count > 0)
            {
                var details = string.Join("; ", affectedAppointments.Select(a =>
                    $"{a.AppointmentCode} ({a.Date:dd/MM/yyyy} {a.StartTime:HH:mm}–{a.EndTime:HH:mm}, {a.PatientName})"));
                throw new BusinessException("LEAVE_HAS_AFFECTED_APPOINTMENTS",
                    $"Có {affectedAppointments.Count} lịch hẹn bị ảnh hưởng: {details}. Cần giải quyết lịch hẹn trước khi duyệt.");
            }

            leave.Status = DoctorLeaveRequestStatus.Approved;
            leave.AdminNote = request.AdminNote;
            RecordLeaveAudit(UserActionAudit.ApproveLeaveRequest, leave, "Quản trị duyệt đơn nghỉ phép");

            var doctorUserId = await _dbContext.Doctors
                .Where(d => d.Id == leave.DoctorId)
                .Select(d => d.UserId)
                .FirstOrDefaultAsync();

            if (doctorUserId != Guid.Empty)
            {
                _dbContext.Notifications.Add(new ClinicManagement.Domain.Entities.Notification
                {
                    UserId = doctorUserId,
                    Type = NotificationType.LeaveRequest,
                    Title = "Đơn nghỉ phép đã được duyệt",
                    Message = $"Đơn nghỉ phép từ {leave.StartDateTime:dd/MM/yyyy HH\\:mm} đến {leave.EndDateTime:dd/MM/yyyy HH\\:mm} của bạn đã được chấp thuận.",
                    Route = "/doctor/schedule",
                    RelatedEntityType = "DoctorLeaveRequest",
                    RelatedEntityId = leave.Id.ToString(),
                    DedupeKey = $"leave_proc_{leave.Id}_approved",
                    IsRead = false,
                    CreatedAtUtc = DateTime.UtcNow
                });
            }

            await _dbContext.SaveChangesAsync();
            await transaction.CommitAsync();
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    public async Task RejectLeaveRequestAsync(long id, AdminProcessLeaveRequestDto request)
    {
        var leave = await _dbContext.DoctorLeaveRequests.FirstOrDefaultAsync(l => l.Id == id);
        if (leave == null) throw new NotFoundException("Yêu cầu không tồn tại.");

        if (leave.Status != DoctorLeaveRequestStatus.Pending)
            throw new BusinessException("INVALID_STATE", "Chỉ có thể từ chối yêu cầu đang chờ duyệt.");

        leave.Status = DoctorLeaveRequestStatus.Rejected;
        leave.AdminNote = request.AdminNote;
        RecordLeaveAudit(UserActionAudit.RejectLeaveRequest, leave, "Quản trị từ chối đơn nghỉ phép");

        var doctorUserId = await _dbContext.Doctors
            .Where(d => d.Id == leave.DoctorId)
            .Select(d => d.UserId)
            .FirstOrDefaultAsync();

        if (doctorUserId != Guid.Empty)
        {
            _dbContext.Notifications.Add(new ClinicManagement.Domain.Entities.Notification
            {
                UserId = doctorUserId,
                Type = NotificationType.LeaveRequest,
                Title = "Đơn nghỉ phép bị từ chối",
                Message = $"Đơn nghỉ phép từ {leave.StartDateTime:dd/MM/yyyy HH\\:mm} đến {leave.EndDateTime:dd/MM/yyyy HH\\:mm} của bạn đã bị từ chối. Lý do: {request.AdminNote ?? "Không có lý do cụ thể"}.",
                Route = "/doctor/schedule",
                RelatedEntityType = "DoctorLeaveRequest",
                RelatedEntityId = leave.Id.ToString(),
                DedupeKey = $"leave_proc_{leave.Id}_rejected",
                IsRead = false,
                CreatedAtUtc = DateTime.UtcNow
            });
        }

        await _dbContext.SaveChangesAsync();
    }
}
