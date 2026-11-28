using ClinicManagement.Domain.Entities;
using ClinicManagement.Domain.Enums;
using ClinicManagement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ClinicManagement.Infrastructure.Notifications;

internal static class DoctorAppointmentNotification
{
    internal static async Task AddAsync(AppDbContext db, Appointment appointment, string title, long requestId, DateTime nowUtc)
    {
        var recipient = await (from doctor in db.Doctors
                               join user in db.Users on doctor.UserId equals user.Id
                               where doctor.Id == appointment.DoctorId && user.IsActive
                               select (Guid?)user.Id).FirstOrDefaultAsync();
        if (!recipient.HasValue) return;
        db.Notifications.Add(new Notification
        {
            UserId = recipient.Value, Type = NotificationType.Appointment, Title = title, Message = title,
            Route = $"/doctor/appointments/{appointment.Id}", RelatedEntityType = nameof(Appointment),
            RelatedEntityId = appointment.Id.ToString(), DedupeKey = $"appointment-change-doctor-{requestId}", CreatedAtUtc = nowUtc
        });
    }
}
