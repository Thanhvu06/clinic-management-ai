using ClinicManagement.Application.Common.Interfaces;
using ClinicManagement.Application.Notifications.DTOs;
using ClinicManagement.Domain.Entities;
using ClinicManagement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ClinicManagement.Infrastructure.Notifications;

internal static class VisitNotificationDetails
{
    internal static async Task ApplyAsync(AppDbContext db, IDateTimeProvider clock, Guid userId,
        IReadOnlyList<NotificationDto> notifications, CancellationToken ct)
    {
        static bool IsVisit(NotificationDto item) => item.RelatedEntityType == nameof(PatientVisit);
        static bool IsCheckIn(NotificationDto item) => item.RelatedEntityType == nameof(Appointment) &&
            item.Title is "Tiếp nhận khám thành công" or "Bệnh nhân đã đến phòng khám";

        var candidates = notifications.Where(item => IsVisit(item) || IsCheckIn(item))
            .Select(item => (Item: item, Id: long.TryParse(item.RelatedEntityId, out var id) ? id : 0))
            .Where(row => row.Id > 0).ToArray();
        if (candidates.Length == 0) return;

        var visitIds = candidates.Where(row => IsVisit(row.Item)).Select(row => row.Id).Distinct().ToArray();
        var appointmentIds = candidates.Where(row => IsCheckIn(row.Item)).Select(row => row.Id).Distinct().ToArray();
        var rows = await db.PatientVisits.AsNoTracking()
            .Where(v => visitIds.Contains(v.Id) || (v.AppointmentId.HasValue && appointmentIds.Contains(v.AppointmentId.Value)))
            .Select(v => new
            {
                v.Id, v.AppointmentId, v.CheckedInAtUtc, v.QueueNumber,
                Code = v.ShortCode ?? v.VisitCode,
                Patient = v.Patient.FullName,
                Department = v.Department.Name,
                DoctorId = v.AssignedDoctor == null ? (Guid?)null : v.AssignedDoctor.UserId,
                DoctorName = db.Users.Where(u => v.AssignedDoctor != null && u.Id == v.AssignedDoctor.UserId)
                    .Select(u => u.FullName).FirstOrDefault()
            }).ToListAsync(ct);
        var byVisit = rows.ToDictionary(v => v.Id);
        var byAppointment = rows.Where(v => v.AppointmentId.HasValue).ToDictionary(v => v.AppointmentId!.Value);

        foreach (var (item, id) in candidates)
        {
            var visit = IsVisit(item) ? byVisit.GetValueOrDefault(id) : byAppointment.GetValueOrDefault(id);
            if (visit == null) continue;

            var action = item.Title switch
            {
                "Tiếp nhận khám thành công" => $"Tiếp nhận khám thành công (số thứ tự {visit.QueueNumber})",
                "Bệnh nhân đã đến phòng khám" => "Bệnh nhân đã có mặt tại phòng chờ",
                "Chờ lập hóa đơn" => "Lượt khám đã hoàn tất, chờ lập hóa đơn",
                _ => item.Title
            };
            var time = clock.ConvertUtcToVietnam(visit.CheckedInAtUtc);
            item.Message = $"{action} · {visit.Patient} · {time:dd/MM HH:mm} · {visit.DoctorName ?? visit.Department} · {visit.Code}";
            item.Route = item.Route switch
            {
                { } route when route.StartsWith("/doctor/", StringComparison.Ordinal) =>
                    visit.DoctorId == userId ? $"/doctor/visits/{visit.Id}/examination" : "/doctor/queue",
                "/reception" or "/reception/appointments" => $"/reception?visitId={visit.Id}",
                "/patient/appointments" when visit.AppointmentId.HasValue => $"/patient/appointments?appointmentId={visit.AppointmentId}",
                _ => item.Route
            };
        }
    }
}
