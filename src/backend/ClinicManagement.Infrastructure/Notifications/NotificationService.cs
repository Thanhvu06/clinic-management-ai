using ClinicManagement.Application.Authentication.Interfaces;
using ClinicManagement.Application.Common.Interfaces;
using ClinicManagement.Application.Common.Models;
using ClinicManagement.Application.Notifications.DTOs;
using ClinicManagement.Application.Notifications.Interfaces;
using ClinicManagement.Domain.Entities;
using ClinicManagement.Domain.Enums;
using ClinicManagement.Infrastructure.Expiry;
using ClinicManagement.Infrastructure.Persistence;
using ClinicManagement.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace ClinicManagement.Infrastructure.Notifications;

public class NotificationService : INotificationService
{
    private readonly AppDbContext _dbContext;
    private readonly ICurrentUserService _currentUserService;
    private readonly ILogger<NotificationService> _logger;
    private readonly IDateTimeProvider _clock;

    public NotificationService(
        AppDbContext dbContext,
        ICurrentUserService currentUserService,
        ILogger<NotificationService> logger,
        IDateTimeProvider? clock = null)
    {
        _dbContext = dbContext;
        _currentUserService = currentUserService;
        _logger = logger;
        _clock = clock ?? new DateTimeProvider();
    }

    public async Task<PagedResult<NotificationDto>> GetCurrentUserNotificationsAsync(
        int page = 1,
        int pageSize = 20,
        bool? isRead = null,
        NotificationType? type = null,
        CancellationToken cancellationToken = default,
        NotificationGroup? group = null)
    {
        var userId = _currentUserService.UserId;
        if (!userId.HasValue)
        {
            throw new UnauthorizedAccessException("Người dùng chưa đăng nhập.");
        }

        if (page < 1) page = 1;
        if (pageSize < 1) pageSize = 20;
        pageSize = Math.Min(pageSize, 100);

        var query = VisibleNotifications(userId.Value);

        if (isRead.HasValue)
        {
            query = query.Where(n => n.IsRead == isRead.Value);
        }

        if (type.HasValue)
        {
            query = query.Where(n => n.Type == type.Value);
        }

        var taskTypes = NotificationGroups.TaskTypes;
        var appointmentTypes = NotificationGroups.AppointmentTypes;
        query = group switch
        {
            NotificationGroup.Tasks => query.Where(n => taskTypes.Contains(n.Type) || n.RelatedEntityType == PendingAppointmentExpiryRule.SummaryEntity),
            NotificationGroup.Appointments => query.Where(n => appointmentTypes.Contains(n.Type) && n.RelatedEntityType != PendingAppointmentExpiryRule.SummaryEntity),
            NotificationGroup.System => query.Where(n => !taskTypes.Contains(n.Type) && !appointmentTypes.Contains(n.Type)),
            _ => query
        };
        var totalItems = await query.CountAsync(cancellationToken);

        var items = await query
            .OrderByDescending(n => n.CreatedAtUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(n => new NotificationDto
            {
                Id = n.Id,
                Type = n.Type,
                Title = n.Title,
                Message = n.Message,
                Route = n.Route,
                RelatedEntityType = n.RelatedEntityType,
                RelatedEntityId = n.RelatedEntityId,
                IsRead = n.IsRead,
                CreatedAtUtc = n.CreatedAtUtc,
                ReadAtUtc = n.ReadAtUtc
            })
            .ToListAsync(cancellationToken);

        await AppointmentNotificationDetails.ApplyAsync(_dbContext, items, cancellationToken);
        await VisitNotificationDetails.ApplyAsync(_dbContext, _clock, userId.Value, items, cancellationToken);
        await NotificationDisplayCodes.ApplyAsync(_dbContext, items, cancellationToken);
        return new PagedResult<NotificationDto>(items, totalItems, page, pageSize);
    }

    public async Task<UnreadNotificationCountDto> GetCurrentUserUnreadCountAsync(CancellationToken cancellationToken = default)
    {
        var userId = _currentUserService.UserId;
        if (!userId.HasValue)
        {
            return new UnreadNotificationCountDto(0);
        }

        var counts = await VisibleNotifications(userId.Value).Where(n => !n.IsRead)
            .GroupBy(n => new { n.Type, IsSummary = n.RelatedEntityType == PendingAppointmentExpiryRule.SummaryEntity })
            .Select(g => new { g.Key.Type, g.Key.IsSummary, Count = g.Count() }).ToListAsync(cancellationToken);
        var total = counts.Sum(x => x.Count);
        var tasks = counts.Where(x => x.IsSummary || NotificationGroups.TaskTypes.Contains(x.Type)).Sum(x => x.Count);
        var appointments = counts.Where(x => !x.IsSummary && NotificationGroups.AppointmentTypes.Contains(x.Type)).Sum(x => x.Count);
        return new UnreadNotificationCountDto(total) { Tasks = tasks, Appointments = appointments, System = total - tasks - appointments };
    }

    private IQueryable<Notification> VisibleNotifications(Guid userId) => _dbContext.Notifications.AsNoTracking()
        .Where(n => n.UserId == userId &&
            (n.Route == null || !n.Route.StartsWith("/doctor/appointments") ||
                (n.Title != "Quá hạn xác nhận" && n.Title != "Lịch khám mới chờ tiếp nhận")));

    public async Task<bool> MarkAsReadAsync(long id, CancellationToken cancellationToken = default)
    {
        var userId = _currentUserService.UserId;
        if (!userId.HasValue)
        {
            throw new UnauthorizedAccessException("Người dùng chưa đăng nhập.");
        }

        var notification = await _dbContext.Notifications
            .FirstOrDefaultAsync(n => n.Id == id && n.UserId == userId.Value, cancellationToken);

        if (notification == null)
        {
            return false;
        }

        if (!notification.IsRead)
        {
            notification.IsRead = true;
            notification.ReadAtUtc = DateTime.UtcNow;
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        return true;
    }

    public async Task<int> MarkAllAsReadAsync(CancellationToken cancellationToken = default)
    {
        var userId = _currentUserService.UserId;
        if (!userId.HasValue)
        {
            throw new UnauthorizedAccessException("Người dùng chưa đăng nhập.");
        }

        var unreadList = await _dbContext.Notifications
            .Where(n => n.UserId == userId.Value && !n.IsRead)
            .ToListAsync(cancellationToken);

        if (unreadList.Count == 0)
        {
            return 0;
        }

        var now = DateTime.UtcNow;
        foreach (var notification in unreadList)
        {
            notification.IsRead = true;
            notification.ReadAtUtc = now;
        }

        await _dbContext.SaveChangesAsync(cancellationToken);
        return unreadList.Count;
    }

    public async Task<NotificationDto?> CreateNotificationAsync(CreateNotificationRequest request, CancellationToken cancellationToken = default)
    {
        if (!string.IsNullOrEmpty(request.DedupeKey))
        {
            var exists = await _dbContext.Notifications
                .AnyAsync(n => n.DedupeKey == request.DedupeKey, cancellationToken);

            if (exists)
            {
                _logger.LogInformation("Notification with DedupeKey {DedupeKey} already exists. Skipping duplicate.", request.DedupeKey);
                return null;
            }
        }

        var notification = new Notification
        {
            UserId = request.UserId,
            Type = request.Type,
            Title = request.Title,
            Message = request.Message,
            Route = request.Route,
            RelatedEntityType = request.RelatedEntityType,
            RelatedEntityId = request.RelatedEntityId,
            DedupeKey = request.DedupeKey,
            IsRead = false,
            CreatedAtUtc = DateTime.UtcNow
        };

        _dbContext.Notifications.Add(notification);

        try
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (request.DedupeKey != null && ex is not DbUpdateConcurrencyException)
        {
            _logger.LogWarning(ex, "Concurrency deduplication caught for key: {DedupeKey}", request.DedupeKey);
            return null;
        }

        return new NotificationDto
        {
            Id = notification.Id,
            Type = notification.Type,
            Title = notification.Title,
            Message = notification.Message,
            Route = notification.Route,
            RelatedEntityType = notification.RelatedEntityType,
            RelatedEntityId = notification.RelatedEntityId,
            IsRead = notification.IsRead,
            CreatedAtUtc = notification.CreatedAtUtc,
            ReadAtUtc = notification.ReadAtUtc
        };
    }

    public async Task CreateNotificationsForRolesAsync(
        IEnumerable<string> roles,
        NotificationType type,
        string title,
        string message,
        string? route = null,
        string? relatedEntityType = null,
        string? relatedEntityId = null,
        string? dedupeKeyPrefix = null,
        CancellationToken cancellationToken = default)
    {
        var roleNames = roles.ToList();
        var roleIds = await _dbContext.Roles
            .Where(r => roleNames.Contains(r.Name!))
            .Select(r => r.Id)
            .ToListAsync(cancellationToken);

        if (roleIds.Count == 0) return;

        var userIdsInRoles = await _dbContext.UserRoles
            .Where(ur => roleIds.Contains(ur.RoleId))
            .Select(ur => ur.UserId)
            .Distinct()
            .ToListAsync(cancellationToken);

        if (userIdsInRoles.Count == 0) return;

        var activeUserIds = await _dbContext.Users
            .Where(u => userIdsInRoles.Contains(u.Id) && u.IsActive)
            .Select(u => u.Id)
            .ToListAsync(cancellationToken);

        var now = DateTime.UtcNow;
        foreach (var userId in activeUserIds)
        {
            string? dedupeKey = null;
            if (!string.IsNullOrEmpty(dedupeKeyPrefix))
            {
                dedupeKey = $"{dedupeKeyPrefix}_{userId}";
                var exists = await _dbContext.Notifications
                    .AnyAsync(n => n.DedupeKey == dedupeKey, cancellationToken);
                if (exists) continue;
            }

            var notification = new Notification
            {
                UserId = userId,
                Type = type,
                Title = title,
                Message = message,
                Route = route,
                RelatedEntityType = relatedEntityType,
                RelatedEntityId = relatedEntityId,
                DedupeKey = dedupeKey,
                IsRead = false,
                CreatedAtUtc = now
            };

            _dbContext.Notifications.Add(notification);
        }

        try
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex)
        {
            _logger.LogWarning(ex, "DbUpdateException occurred during bulk role notification creation.");
        }
    }
}
