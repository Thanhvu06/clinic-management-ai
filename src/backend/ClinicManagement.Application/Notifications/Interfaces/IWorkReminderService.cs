using ClinicManagement.Application.Notifications.DTOs;

namespace ClinicManagement.Application.Notifications.Interfaces;

public interface IWorkReminderService
{
    Task<IReadOnlyList<WorkReminder>> GetAsync(string role, CancellationToken ct);
}
