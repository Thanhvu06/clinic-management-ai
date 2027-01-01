using ClinicManagement.Application.AI.Tools;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace ClinicManagement.Infrastructure.Appointments;

/// <summary>The safety rules compile on first use, which takes seconds; doing it at startup keeps the first patient from waiting.</summary>
public sealed class BookingReasonCheckWarmup(IServiceScopeFactory scopes) : BackgroundService
{
    protected override Task ExecuteAsync(CancellationToken stoppingToken) => Task.Run(() =>
    {
        using var scope = scopes.CreateScope();
        scope.ServiceProvider.GetRequiredService<IAiSafetyGuard>().Inspect("Khám sức khỏe định kỳ");
    }, stoppingToken);
}
