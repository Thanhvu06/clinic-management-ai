using ClinicManagement.Application.Notifications.DTOs;
using ClinicManagement.Domain.Entities;
using ClinicManagement.Domain.Enums;
using ClinicManagement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ClinicManagement.Infrastructure.Notifications;

internal static class AppointmentNotificationDetails
{
    public static async Task ApplyAsync(AppDbContext db, IReadOnlyList<NotificationDto> notifications, CancellationToken ct)
    {
        var related = notifications.Where(n => n.Type is NotificationType.Appointment or NotificationType.AppointmentChangeRequest or NotificationType.Revisit)
            .Where(n => n.RelatedEntityType is nameof(Appointment) or nameof(AppointmentChangeRequest) or nameof(RevisitRequest))
            .Where(n => long.TryParse(n.RelatedEntityId, out _)).ToArray();
        if (related.Length == 0) return;

        long[] Ids(string type) => related.Where(n => n.RelatedEntityType == type).Select(n => long.Parse(n.RelatedEntityId!)).Distinct().ToArray();
        var appointmentIds = Ids(nameof(Appointment)).ToHashSet();
        var requestIds = Ids(nameof(AppointmentChangeRequest));
        var revisitIds = Ids(nameof(RevisitRequest));
        var requests = requestIds.Length == 0 ? new Dictionary<long, long>() : await db.AppointmentChangeRequests
            .Where(r => requestIds.Contains(r.Id)).ToDictionaryAsync(r => r.Id, r => r.AppointmentId, ct);
        var revisits = revisitIds.Length == 0 ? new Dictionary<long, long>() : await db.RevisitRequests
            .Where(r => revisitIds.Contains(r.Id)).ToDictionaryAsync(r => r.Id, r => r.AppointmentId, ct);
        appointmentIds.UnionWith(requests.Values);
        appointmentIds.UnionWith(revisits.Values);
        if (appointmentIds.Count == 0) return;

        var details = await db.Appointments.AsNoTracking().Where(a => appointmentIds.Contains(a.Id))
            .Select(a => new
            {
                a.Id, a.AppointmentDate, a.StartTime, Code = a.ShortCode ?? a.AppointmentCode,
                Patient = db.Users.Where(u => u.Id == a.Patient.UserId).Select(u => u.FullName).FirstOrDefault() ?? a.Patient.FullName,
                Doctor = db.Users.Where(u => u.Id == a.Doctor.UserId).Select(u => u.FullName).FirstOrDefault(),
                Specialty = a.Specialty.Name
            }).ToDictionaryAsync(a => a.Id, ct);

        foreach (var notification in related)
        {
            var entityId = long.Parse(notification.RelatedEntityId!);
            var appointmentId = notification.RelatedEntityType switch
            {
                nameof(AppointmentChangeRequest) => requests.GetValueOrDefault(entityId),
                nameof(RevisitRequest) => revisits.GetValueOrDefault(entityId),
                _ => entityId
            };
            if (!details.TryGetValue(appointmentId, out var detail)) continue;
            var action = notification.Title switch
            {
                "Đặt lịch khám thành công" when notification.Route == "/patient/appointments" => "Đã gửi lịch khám, đang chờ xác nhận",
                "Bệnh nhân đã đến phòng khám" => "Bệnh nhân đã có mặt tại phòng chờ",
                _ => notification.Title
            };
            notification.Message = $"{action} · {detail.Patient} · {detail.AppointmentDate:dd/MM} {detail.StartTime:HH\\:mm} · {detail.Doctor ?? detail.Specialty} · {detail.Code}";
            notification.Route = notification.Route switch
            {
                "/patient/appointments" => $"/patient/appointments?appointmentId={appointmentId}",
                "/reception/appointments" => $"/reception/appointments?appointmentId={appointmentId}",
                "/reception/change-requests" when notification.RelatedEntityType == nameof(AppointmentChangeRequest) => $"/reception/change-requests?requestId={entityId}",
                "/doctor/appointments" => $"/doctor/appointments/{appointmentId}",
                _ => notification.Route
            };
        }
    }
}
