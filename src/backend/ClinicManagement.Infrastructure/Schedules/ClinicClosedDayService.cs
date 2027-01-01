using System.Globalization;
using ClinicManagement.Application.Authentication.Interfaces;
using ClinicManagement.Application.Common.Exceptions;
using ClinicManagement.Application.Common.Interfaces;
using ClinicManagement.Application.Schedules;
using ClinicManagement.Application.Schedules.DTOs;
using ClinicManagement.Application.Schedules.Interfaces;
using ClinicManagement.Domain.Entities;
using ClinicManagement.Domain.Enums;
using ClinicManagement.Infrastructure.Common;
using ClinicManagement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ClinicManagement.Infrastructure.Schedules;

public class ClinicClosedDayService : IClinicClosedDayService
{
    public const int MaxDaysPerRequest = 15;
    private const int DefaultPublicWindowDays = 14;
    private const int MaxPublicRangeDays = 366;
    private const int MaxReasonLength = 200;

    private readonly AppDbContext _dbContext;
    private readonly ICurrentUserService _currentUser;
    private readonly IDateTimeProvider _dateTimeProvider;

    public ClinicClosedDayService(
        AppDbContext dbContext,
        ICurrentUserService currentUser,
        IDateTimeProvider dateTimeProvider)
    {
        _dbContext = dbContext;
        _currentUser = currentUser;
        _dateTimeProvider = dateTimeProvider;
    }

    public async Task<List<ClinicClosedDayDto>> GetAdminClosedDaysAsync(bool includePast = false, CancellationToken cancellationToken = default)
    {
        var today = _dateTimeProvider.VietnamToday;
        var query = _dbContext.ClinicClosedDays.AsNoTracking();
        if (!includePast)
            query = query.Where(x => x.ClosedDate >= today);

        var rows = await (from day in query
                          join user in _dbContext.Users.AsNoTracking() on day.CreatedByUserId equals user.Id into users
                          from creator in users.DefaultIfEmpty()
                          orderby day.ClosedDate
                          select new
                          {
                              day.Id,
                              day.ClosedDate,
                              day.Reason,
                              day.CreatedByUserId,
                              CreatedByName = creator != null ? creator.FullName : "Quản trị viên",
                              day.CreatedAtUtc
                          }).ToListAsync(cancellationToken);

        if (rows.Count == 0)
            return [];

        var dates = rows.Select(x => x.ClosedDate).ToList();
        var affectedCounts = await _dbContext.Appointments.AsNoTracking()
            .Where(a => dates.Contains(a.AppointmentDate) && AppointmentStatusExtensions.HoldingSlotStatuses.Contains(a.Status))
            .GroupBy(a => a.AppointmentDate)
            .Select(g => new { Date = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Date, x => x.Count, cancellationToken);

        return rows.Select(x => new ClinicClosedDayDto
        {
            Id = x.Id,
            ClosedDate = x.ClosedDate,
            Reason = x.Reason,
            CreatedByUserId = x.CreatedByUserId,
            CreatedByName = x.CreatedByName,
            CreatedAtUtc = x.CreatedAtUtc,
            AffectedAppointmentsCount = affectedCounts.GetValueOrDefault(x.ClosedDate)
        }).ToList();
    }

    public async Task<List<PublicClinicClosedDayDto>> GetPublicClosedDaysAsync(
        DateOnly? fromDate = null,
        DateOnly? toDate = null,
        CancellationToken cancellationToken = default)
    {
        var today = _dateTimeProvider.VietnamToday;
        var start = fromDate ?? today;
        var end = toDate ?? start.AddDays(DefaultPublicWindowDays);
        if (end < start)
            (start, end) = (end, start);
        if (end.DayNumber - start.DayNumber > MaxPublicRangeDays)
            end = start.AddDays(MaxPublicRangeDays);

        return await _dbContext.ClinicClosedDays.AsNoTracking()
            .Where(x => x.ClosedDate >= start && x.ClosedDate <= end)
            .OrderBy(x => x.ClosedDate)
            .Select(x => new PublicClinicClosedDayDto
            {
                ClosedDate = x.ClosedDate,
                Reason = x.Reason
            })
            .ToListAsync(cancellationToken);
    }

    public async Task<List<ClosedDayAffectedAppointmentDto>> GetAffectedAppointmentsAsync(long closedDayId, CancellationToken cancellationToken = default)
    {
        var closedDay = await _dbContext.ClinicClosedDays.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == closedDayId, cancellationToken)
            ?? throw new NotFoundException("Ngày nghỉ không tồn tại.");

        return await LoadAffectedAppointmentsAsync([closedDay.ClosedDate], cancellationToken);
    }

    public async Task<CreateClinicClosedDaysResultDto> CreateClosedDaysAsync(
        CreateClinicClosedDaysRequest request,
        CancellationToken cancellationToken = default)
    {
        var userId = _currentUser.UserId is { } id && id != Guid.Empty
            ? id
            : throw new UnauthorizedException("Chưa đăng nhập.");

        var entries = NormalizeEntries(request);
        var today = _dateTimeProvider.VietnamToday;
        var pastDates = entries.Where(x => x.ClosedDate < today).Select(x => x.ClosedDate).ToList();
        if (pastDates.Count > 0)
        {
            throw new BusinessException(
                "PAST_DATE",
                $"Không thể thêm ngày nghỉ đã qua ({string.Join(", ", pastDates.Select(ClinicClosedDayMessages.FormatDate))}).");
        }

        var targetDates = entries.Select(x => x.ClosedDate).ToList();
        var existingDates = await _dbContext.ClinicClosedDays.AsNoTracking()
            .Where(x => targetDates.Contains(x.ClosedDate))
            .OrderBy(x => x.ClosedDate)
            .Select(x => x.ClosedDate)
            .ToListAsync(cancellationToken);

        if (existingDates.Count > 0)
        {
            throw new ConflictException(
                "CLINIC_CLOSED_DAY_DUPLICATE",
                $"Ngày {string.Join(", ", existingDates.Select(ClinicClosedDayMessages.FormatDate))} đã được thiết lập là ngày nghỉ.");
        }

        var affected = await LoadAffectedAppointmentsAsync(targetDates, cancellationToken);
        if (affected.Count > 0 && !request.ConfirmAffectedAppointments)
        {
            return new CreateClinicClosedDaysResultDto
            {
                Saved = false,
                RequiresConfirmation = true,
                AffectedAppointmentsCount = affected.Count,
                AffectedAppointments = affected,
                Message = $"Có {affected.Count} lịch hẹn đang hoạt động trong khoảng ngày nghỉ đã chọn. Hệ thống không tự hủy lịch hẹn; vui lòng xác nhận nếu muốn tiếp tục lưu."
            };
        }

        var nowUtc = _dateTimeProvider.UtcNow;
        var entities = entries.Select(entry => new ClinicClosedDay
        {
            ClosedDate = entry.ClosedDate,
            Reason = entry.Reason,
            CreatedByUserId = userId,
            CreatedAtUtc = nowUtc
        }).ToList();

        await using var transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            _dbContext.ClinicClosedDays.AddRange(entities);
            await _dbContext.SaveChangesAsync(cancellationToken);

            foreach (var entity in entities)
            {
                UserActionAudit.Record(
                    _dbContext,
                    userId,
                    UserActionAudit.CreateClinicClosedDay,
                    nameof(ClinicClosedDay),
                    entity.Id,
                    $"Thêm ngày nghỉ phòng khám {ClinicClosedDayMessages.FormatDate(entity.ClosedDate)} ({entity.Reason})",
                    nowUtc);
            }

            await _dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            await transaction.RollbackAsync(cancellationToken);
            _dbContext.ChangeTracker.Clear();
            throw new ConflictException(
                "CLINIC_CLOSED_DAY_DUPLICATE",
                "Một hoặc nhiều ngày đã được thiết lập là ngày nghỉ trước đó.");
        }

        var creatorName = await _dbContext.Users.AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => u.FullName)
            .FirstOrDefaultAsync(cancellationToken) ?? "Quản trị viên";
        var affectedByDate = affected.GroupBy(a => a.Date).ToDictionary(g => g.Key, g => g.Count());

        return new CreateClinicClosedDaysResultDto
        {
            Saved = true,
            RequiresConfirmation = false,
            AffectedAppointmentsCount = affected.Count,
            AffectedAppointments = affected,
            CreatedDays = entities.Select(e => new ClinicClosedDayDto
            {
                Id = e.Id,
                ClosedDate = e.ClosedDate,
                Reason = e.Reason,
                CreatedByUserId = e.CreatedByUserId,
                CreatedByName = creatorName,
                CreatedAtUtc = e.CreatedAtUtc,
                AffectedAppointmentsCount = affectedByDate.GetValueOrDefault(e.ClosedDate)
            }).ToList(),
            Message = entities.Count == 1
                ? $"Đã thêm ngày nghỉ {ClinicClosedDayMessages.FormatDate(entities[0].ClosedDate)}."
                : $"Đã thêm {entities.Count} ngày nghỉ phòng khám."
        };
    }

    public async Task DeleteClosedDayAsync(long id, CancellationToken cancellationToken = default)
    {
        var userId = _currentUser.UserId is { } uid && uid != Guid.Empty
            ? uid
            : throw new UnauthorizedException("Chưa đăng nhập.");

        var entity = await _dbContext.ClinicClosedDays.FirstOrDefaultAsync(x => x.Id == id, cancellationToken)
            ?? throw new NotFoundException("Ngày nghỉ không tồn tại.");

        _dbContext.ClinicClosedDays.Remove(entity);
        UserActionAudit.Record(
            _dbContext,
            userId,
            UserActionAudit.DeleteClinicClosedDay,
            nameof(ClinicClosedDay),
            entity.Id,
            $"Xóa ngày nghỉ phòng khám {ClinicClosedDayMessages.FormatDate(entity.ClosedDate)} ({entity.Reason})",
            _dateTimeProvider.UtcNow);

        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    private static List<CreateClinicClosedDayItem> NormalizeEntries(CreateClinicClosedDaysRequest request)
    {
        if (request.Items is { Count: > 0 })
        {
            if (request.Items.Count > MaxDaysPerRequest)
                throw new BusinessException("RANGE_TOO_LARGE", $"Chỉ được thêm tối đa {MaxDaysPerRequest} ngày nghỉ mỗi lần.");

            var seen = new HashSet<DateOnly>();
            var list = new List<CreateClinicClosedDayItem>(request.Items.Count);
            foreach (var item in request.Items)
            {
                var reason = ValidateReason(item.Reason);
                if (!seen.Add(item.ClosedDate))
                {
                    throw new ConflictException(
                        "CLINIC_CLOSED_DAY_DUPLICATE",
                        $"Ngày {ClinicClosedDayMessages.FormatDate(item.ClosedDate)} bị trùng lặp trong yêu cầu.");
                }
                list.Add(new CreateClinicClosedDayItem { ClosedDate = item.ClosedDate, Reason = reason });
            }

            return list.OrderBy(x => x.ClosedDate).ToList();
        }

        if (!request.FromDate.HasValue)
            throw new ValidationException("FromDate", "Vui lòng chọn ngày nghỉ.");

        var from = request.FromDate.Value;
        var to = request.ToDate ?? from;
        if (to < from)
            throw new ValidationException("ToDate", "Ngày kết thúc phải lớn hơn hoặc bằng ngày bắt đầu.");

        var count = to.DayNumber - from.DayNumber + 1;
        if (count > MaxDaysPerRequest)
            throw new BusinessException("RANGE_TOO_LARGE", $"Khoảng ngày nghỉ tối đa {MaxDaysPerRequest} ngày mỗi lần.");

        var normalizedReason = ValidateReason(request.Reason);
        var entries = new List<CreateClinicClosedDayItem>(count);
        for (var d = from; d <= to; d = d.AddDays(1))
        {
            entries.Add(new CreateClinicClosedDayItem { ClosedDate = d, Reason = normalizedReason });
        }

        return entries;
    }

    private static string ValidateReason(string? reason)
    {
        var trimmed = reason?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(trimmed))
            throw new ValidationException("Reason", "Vui lòng nhập lý do nghỉ.");
        if (trimmed.Length > MaxReasonLength)
            throw new ValidationException("Reason", $"Lý do nghỉ không được vượt quá {MaxReasonLength} ký tự.");
        return trimmed;
    }

    private async Task<List<ClosedDayAffectedAppointmentDto>> LoadAffectedAppointmentsAsync(
        IReadOnlyCollection<DateOnly> dates,
        CancellationToken cancellationToken)
    {
        if (dates.Count == 0)
            return [];

        return await (from a in _dbContext.Appointments.AsNoTracking()
                      join pu in _dbContext.Users.AsNoTracking() on a.Patient.UserId equals (Guid?)pu.Id into patientUsers
                      from patientUser in patientUsers.DefaultIfEmpty()
                      join du in _dbContext.Users.AsNoTracking() on a.Doctor.UserId equals du.Id into doctorUsers
                      from doctorUser in doctorUsers.DefaultIfEmpty()
                      join s in _dbContext.Specialties.AsNoTracking() on a.SpecialtyId equals s.Id
                      where dates.Contains(a.AppointmentDate)
                            && AppointmentStatusExtensions.HoldingSlotStatuses.Contains(a.Status)
                      orderby a.AppointmentDate, a.StartTime, a.Id
                      select new ClosedDayAffectedAppointmentDto
                      {
                          Id = a.Id,
                          AppointmentCode = a.ShortCode ?? a.AppointmentCode,
                          PatientName = patientUser != null ? patientUser.FullName : (a.Patient.FullName ?? "Bệnh nhân"),
                          DoctorName = doctorUser != null ? doctorUser.FullName : "Bác sĩ",
                          SpecialtyName = s.Name,
                          Date = a.AppointmentDate,
                          StartTime = a.StartTime,
                          EndTime = a.EndTime,
                          Status = a.Status.ToString(),
                          HasPendingChangeRequest = a.ChangeRequests.Any(r => r.Status == AppointmentChangeRequestStatus.Pending)
                      }).ToListAsync(cancellationToken);
    }
}
