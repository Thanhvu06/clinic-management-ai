using ClinicManagement.Application.Common.Expiry;
using ClinicManagement.Application.Common.Interfaces;
using ClinicManagement.Domain.Entities;
using ClinicManagement.Domain.Enums;
using ClinicManagement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ClinicManagement.Infrastructure.Expiry;

public sealed class PendingAppointmentExpiryRule(AppDbContext db, IDateTimeProvider clock, IOptions<ExpiryRulesOptions> options)
    : ExpiryRule(db, clock, options)
{
    public const string Reason = "Quá hạn xác nhận";
    public const string SummaryEntity = "AppointmentExpirySummary";
    private readonly Dictionary<Guid, int> counts = new();
    private Guid runId;

    public override Task<int> RunAsync(CancellationToken cancellationToken = default)
    {
        counts.Clear();
        runId = Guid.NewGuid();
        return base.RunAsync(cancellationToken);
    }

    protected override async Task<int> ApplyBatchAsync(CancellationToken ct)
    {
        var now = Clock.VietnamNow;
        var date = DateOnly.FromDateTime(now);
        var time = TimeOnly.FromDateTime(now);
        var items = await Db.Appointments.Where(a => a.Status == AppointmentStatus.Pending &&
                (a.AppointmentDate < date || a.AppointmentDate == date && a.StartTime <= time) && a.PatientVisit == null)
            .OrderBy(a => a.Id).Take(Options.BatchSize).ToListAsync(ct);
        foreach (var a in items) await ChangeAppointmentAsync(a, AppointmentStatus.Cancelled, Reason, ct);
        var batchRecipients = new Dictionary<Guid, int>();
        foreach (var group in items.GroupBy(a => a.FacilityId))
        {
            foreach (var recipient in await ReceptionRecipients(group.Key).ToListAsync(ct))
                batchRecipients[recipient] = batchRecipients.GetValueOrDefault(recipient) + group.Count();
        }

        foreach (var (recipient, batchCount) in batchRecipients)
        {
            var key = $"pending-expiry-{runId:N}-{recipient:N}";
            var previous = counts.GetValueOrDefault(recipient);
            var notification = previous == 0 ? null : await Db.Notifications.SingleAsync(n => n.DedupeKey == key, ct);
            if (notification == null)
            {
                notification = new Notification
                {
                    UserId = recipient, Type = NotificationType.Appointment, DedupeKey = key, RelatedEntityType = SummaryEntity,
                    Route = $"/reception/appointments?expiredOn={date:yyyy-MM-dd}", CreatedAtUtc = Clock.UtcNow
                };
                Db.Notifications.Add(notification);
            }
            var count = previous + batchCount;
            counts[recipient] = count;
            notification.Title = $"{count} lịch hẹn quá hạn xác nhận hôm nay";
            notification.Message = notification.Title;
        }
        return items.Count;
    }
}
