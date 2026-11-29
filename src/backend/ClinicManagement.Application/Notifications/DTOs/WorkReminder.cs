namespace ClinicManagement.Application.Notifications.DTOs;

public sealed record WorkReminder(string Key, string Label, int Count, string Route, IReadOnlyList<WorkReminderDetail>? Details = null);

public sealed record WorkReminderDetail(string Label, string Note, string Route);
