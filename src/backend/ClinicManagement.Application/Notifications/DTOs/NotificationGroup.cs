using ClinicManagement.Domain.Enums;

namespace ClinicManagement.Application.Notifications.DTOs;

public enum NotificationGroup { Tasks, Appointments, System }

public static class NotificationGroups
{
    public static IReadOnlyList<NotificationType> TaskTypes { get; } =
        [NotificationType.AppointmentChangeRequest, NotificationType.LeaveRequest];

    public static IReadOnlyList<NotificationType> AppointmentTypes { get; } =
        [NotificationType.Appointment, NotificationType.Revisit];
}
