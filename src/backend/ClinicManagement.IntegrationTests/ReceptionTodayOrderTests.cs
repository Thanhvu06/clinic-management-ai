using System.Text.Json;
using ClinicManagement.Application.Common.Interfaces;
using ClinicManagement.Domain.Entities;
using ClinicManagement.Domain.Enums;
using ClinicManagement.Infrastructure.Appointments;
using ClinicManagement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ClinicManagement.IntegrationTests;

public sealed class ReceptionTodayOrderTests(CustomWebApplicationFactory factory) : IntegrationTestBase(factory)
{
    [Fact]
    public async Task Today_tab_lists_open_cases_before_finished_ones_by_time_across_pages()
    {
        var prefix = "TQ" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        (string Name, int Minute, AppointmentStatus Status)[] cases =
        [
            ("DONE0", 0, AppointmentStatus.Completed),
            ("NOSHOW5", 5, AppointmentStatus.NoShow),
            ("CONFIRMED30", 30, AppointmentStatus.Confirmed),
            ("CHECKEDIN10", 10, AppointmentStatus.CheckedIn),
            ("DONE40", 40, AppointmentStatus.Completed),
            ("PENDING20", 20, AppointmentStatus.Pending),
            ("CANCELLED25", 25, AppointmentStatus.Cancelled)
        ];
        foreach (var item in cases) await InsertAsync(prefix + item.Name, item.Minute, item.Status);

        var reception = await CreateAuthenticatedClientAsync("rec@test.com");
        var codes = new List<string>();
        for (var page = 1; page <= 3; page++)
        {
            var response = await reception.GetAsync($"/api/v1/reception/appointments?tab=today&status=today&search={prefix}&page={page}&pageSize=2");
            var body = await response.Content.ReadAsStringAsync();
            Assert.True(response.IsSuccessStatusCode, body);
            var data = JsonDocument.Parse(body).RootElement.GetProperty("data");
            Assert.Equal(6, data.GetProperty("totalItems").GetInt32());
            var ids = data.GetProperty("items").EnumerateArray().Select(row => row.GetProperty("id").GetInt64()).ToList();
            codes.AddRange(await NamesAsync(ids, prefix));
        }

        Assert.Equal(["CHECKEDIN10", "PENDING20", "CONFIRMED30", "DONE0", "NOSHOW5", "DONE40"], codes);
    }

    private async Task<List<string>> NamesAsync(List<long> ids, string prefix)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var names = await db.Appointments.Where(a => ids.Contains(a.Id)).ToDictionaryAsync(a => a.Id, a => a.AppointmentCode[prefix.Length..]);
        return ids.Select(id => names[id]).ToList();
    }

    private async Task InsertAsync(string code, int minute, AppointmentStatus status)
    {
        using var scope = Factory.Services.CreateScope();
        var today = scope.ServiceProvider.GetRequiredService<IDateTimeProvider>().VietnamToday;
        var start = new TimeOnly(22, minute);
        var slot = await CreateAvailableSlotAsync(DoctorEntityId, today, start, start.AddMinutes(5));
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        if (status.HoldsSlot()) (await db.AppointmentSlots.SingleAsync(s => s.Id == slot.Id)).IsBooked = true;
        db.Appointments.Add(new Appointment
        {
            AppointmentCode = code, PatientId = Patient1EntityId, DoctorId = DoctorEntityId, SpecialtyId = SpecialtyEntityId,
            AppointmentSlotId = slot.Id, AppointmentDate = today, StartTime = slot.StartTime, EndTime = slot.EndTime,
            Reason = "Kiểm thử thứ tự hôm nay", Status = status
        });
        await db.SaveChangesAsync();
    }
}
