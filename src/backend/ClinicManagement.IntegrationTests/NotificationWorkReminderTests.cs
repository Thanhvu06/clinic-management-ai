using System.Net;
using System.Net.Http.Json;
using ClinicManagement.Application.Common.Expiry;
using ClinicManagement.Application.Common.Interfaces;
using ClinicManagement.Application.Common.Models;
using ClinicManagement.Application.Notifications.DTOs;
using ClinicManagement.Domain.Entities;
using ClinicManagement.Domain.Enums;
using ClinicManagement.Infrastructure.Expiry;
using ClinicManagement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace ClinicManagement.IntegrationTests;

public sealed class NotificationWorkReminderTests(CustomWebApplicationFactory factory) : IntegrationTestBase(factory)
{
    [Fact]
    public async Task Pending_expiry_sends_one_reception_summary_across_batches_and_no_doctor_notifications()
    {
        await using var scope = Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var clock = scope.ServiceProvider.GetRequiredService<IDateTimeProvider>();
        var facility = await db.StaffFacilityAssignments.Where(a => a.UserId == ReceptionistId)
            .Select(a => a.FacilityId).FirstAsync();
        var appointments = Enumerable.Range(0, 3).Select(index =>
            Appointment(clock.VietnamToday.AddDays(-2), new TimeOnly(11, index), facility)).ToArray();
        db.Appointments.AddRange(appointments);
        await db.SaveChangesAsync();

        var rule = new PendingAppointmentExpiryRule(db, clock, Options.Create(new ExpiryRulesOptions { BatchSize = 1 }));
        Assert.Equal(3, await rule.RunAsync());
        Assert.Equal(0, await rule.RunAsync());
        var appointmentIds = appointments.Select(a => a.Id.ToString()).ToArray();
        Assert.Equal(3, await db.Notifications.CountAsync(n => n.UserId == Patient1Id && appointmentIds.Contains(n.RelatedEntityId!)));
        Assert.False(await db.Notifications.AnyAsync(n => n.UserId == DoctorId && appointmentIds.Contains(n.RelatedEntityId!)));

        using var client = await CreateAuthenticatedClientAsync("rec@test.com");
        var unread = await client.GetFromJsonAsync<ApiResponse<UnreadNotificationCountDto>>("/api/v1/notifications/unread-count");
        Assert.Equal(1, unread!.Data!.Tasks);
        var tasks = await client.GetFromJsonAsync<ApiResponse<PagedResult<NotificationDto>>>("/api/v1/notifications?group=Tasks");
        var summary = Assert.Single(tasks!.Data!.Items);
        Assert.Equal("3 lịch hẹn quá hạn xác nhận hôm nay", summary.Title);
        Assert.Equal($"/reception/appointments?expiredOn={clock.VietnamToday:yyyy-MM-dd}", summary.Route);
        var filtered = await client.GetFromJsonAsync<ApiResponse<PagedResult<ClinicManagement.Application.Appointments.DTOs.Reception.ReceptionAppointmentDto>>>(
            $"/api/v1{summary.Route}");
        Assert.Equal(3, filtered!.Data!.TotalItems);
    }

    [Fact]
    public async Task Reminders_follow_role_and_do_not_write_notifications()
    {
        await using var scope = Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var clock = scope.ServiceProvider.GetRequiredService<IDateTimeProvider>();
        var department = await db.Departments.OrderBy(d => d.Id).FirstAsync();
        var later = Appointment(clock.VietnamToday.AddDays(1), new TimeOnly(9, 15), department.FacilityId);
        var today = Appointment(clock.VietnamToday, new TimeOnly(23, 58), department.FacilityId);
        db.Appointments.AddRange(later, today);
        db.AppointmentChangeRequests.Add(new AppointmentChangeRequest
        {
            Appointment = later, RequestedByUserId = Patient1Id, RequestType = AppointmentChangeRequestType.Cancellation
        });
        db.PatientVisits.AddRange(Visit(clock.VietnamToday.AddDays(-1), VisitStatus.InConsultation),
            Visit(clock.VietnamToday, VisitStatus.WaitingForDoctor));
        db.DoctorLeaveRequests.Add(new DoctorLeaveRequest
        {
            DoctorId = DoctorEntityId, StartDateTime = clock.VietnamNow.AddDays(2), EndDateTime = clock.VietnamNow.AddDays(3)
        });
        var medicine = await db.Medicines.FindAsync(MedicineEntityId);
        medicine!.StockQuantity = 1;
        medicine.ReorderLevel = 3;
        await db.SaveChangesAsync();
        var notificationCount = await db.Notifications.CountAsync();

        var reception = await ReadReminders("rec@test.com");
        Assert.Equal(2, reception["pendingAppointments"].Count);
        var next = reception["pendingAppointments"].Details![0];
        Assert.Equal($"/reception/appointments?appointmentId={today.Id}", next.Route);
        Assert.Contains("23:58", next.Note);
        Assert.Equal(1, reception["changeRequests"].Count);
        Assert.Equal(new[] { "changeRequests", "pendingAppointments" }, reception.Keys.Order());

        var doctor = await ReadReminders("doc@test.com");
        Assert.Equal(1, doctor["overdueVisits"].Count);
        Assert.Equal(1, doctor["todayQueue"].Count);
        Assert.Empty(await ReadReminders("doc2@test.com"));

        var admin = await ReadReminders("admin@test.com");
        Assert.Equal(1, admin["leaveRequests"].Count);
        Assert.Equal(1, admin["lowStock"].Count);
        using var patient = await CreateAuthenticatedClientAsync("pat1@test.com");
        Assert.Equal(HttpStatusCode.Forbidden, (await patient.GetAsync("/api/v1/notifications/tasks")).StatusCode);
        Assert.Equal(notificationCount, await db.Notifications.CountAsync());

        PatientVisit Visit(DateOnly date, VisitStatus status) => new()
        {
            VisitCode = Guid.NewGuid().ToString("N"), VisitDate = date, Status = status, PatientId = Patient1EntityId,
            AssignedDoctorId = DoctorEntityId, FacilityId = department.FacilityId, DepartmentId = department.Id,
            CreatedByUserId = ReceptionistId
        };
    }

    private async Task<Dictionary<string, WorkReminder>> ReadReminders(string email)
    {
        using var client = await CreateAuthenticatedClientAsync(email);
        var response = await client.GetFromJsonAsync<ApiResponse<WorkReminder[]>>("/api/v1/notifications/tasks");
        return response!.Data!.ToDictionary(item => item.Key);
    }

    private static Appointment Appointment(DateOnly date, TimeOnly time, long facility) => new()
    {
        AppointmentCode = Guid.NewGuid().ToString("N"), AppointmentDate = date, StartTime = time, EndTime = time.AddMinutes(1),
        Status = AppointmentStatus.Pending, FacilityId = facility, PatientId = Patient1EntityId, DoctorId = DoctorEntityId,
        SpecialtyId = SpecialtyEntityId,
        AppointmentSlot = new AppointmentSlot { DoctorId = DoctorEntityId, SlotDate = date, StartTime = time, EndTime = time.AddMinutes(1), IsBooked = true }
    };
}
