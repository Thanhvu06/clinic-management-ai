using System.Net;
using System.Net.Http.Json;
using ClinicManagement.Application.Appointments.DTOs.ChangeRequests;
using ClinicManagement.Application.Common.Models;
using ClinicManagement.Application.Leaves.DTOs;
using ClinicManagement.Domain.Entities;
using ClinicManagement.Domain.Enums;
using ClinicManagement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace ClinicManagement.IntegrationTests;

public class AdminLeaveAffectedAppointmentsTests(CustomWebApplicationFactory factory) : IntegrationTestBase(factory)
{
    [Fact]
    public async Task AdminCanPreviewOnlyOverlappingAppointmentsThatHoldASlot()
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var date = GetFutureWorkingDate(28);
        var patient = await db.Patients.FirstAsync(p => p.UserId == Patient1Id);
        var patientName = await db.Users.Where(u => u.Id == Patient1Id).Select(u => u.FullName).SingleAsync();
        var leave = new DoctorLeaveRequest
        {
            DoctorId = DoctorEntityId,
            StartDateTime = date.ToDateTime(new(8, 30)),
            EndDateTime = date.ToDateTime(new(10, 0)),
            Reason = "Kiểm thử danh sách lịch hẹn bị ảnh hưởng"
        };
        var affected = Appointment(date, patient.Id, 9, 0, AppointmentStatus.Confirmed);
        var boundary = Appointment(date, patient.Id, 8, 0, AppointmentStatus.Confirmed);
        var cancelled = Appointment(date, patient.Id, 9, 30, AppointmentStatus.Cancelled);
        db.AddRange(leave, affected, boundary, cancelled);
        await db.SaveChangesAsync();

        foreach (var appointment in new[] { affected, boundary })
        {
            db.AppointmentChangeRequests.Add(new AppointmentChangeRequest
            {
                AppointmentId = appointment.Id,
                RequestType = AppointmentChangeRequestType.Reschedule,
                RequestedByUserId = Patient1Id,
                CreatedAt = DateTime.UtcNow
            });
        }
        await db.SaveChangesAsync();

        await AuthenticateAsync("admin@test.com");
        const string endpoint = "/api/v1/admin/leave-requests";
        var list = await Client.GetFromJsonAsync<ApiResponse<PagedResult<AdminLeaveRequestDto>>>($"{endpoint}?doctorId={DoctorEntityId}&status=Pending");
        var listed = Assert.Single(list!.Data!.Items, request => request.Id == leave.Id);
        Assert.Equal(1, listed.AffectedAppointmentsCount);
        Assert.Null(listed.AffectedAppointments);

        var detail = await Client.GetFromJsonAsync<ApiResponse<AdminLeaveRequestDto>>($"{endpoint}/{leave.Id}");
        Assert.Equal(1, detail!.Data!.AffectedAppointmentsCount);
        var actual = Assert.Single(detail.Data.AffectedAppointments!);
        Assert.Equal(affected.Id, actual.Id);
        Assert.Equal(affected.DisplayCode, actual.AppointmentCode);
        Assert.Equal(patientName, actual.PatientName);
        Assert.Equal(date, actual.Date);
        Assert.Equal(new TimeOnly(9, 0), actual.StartTime);
        Assert.Equal(new TimeOnly(9, 30), actual.EndTime);

        var changes = await Client.GetFromJsonAsync<ApiResponse<PagedResult<ChangeRequestDto>>>(
            $"/api/v1/reception/change-requests?appointmentId={affected.Id}&status=Pending");
        var linked = Assert.Single(changes!.Data!.Items);
        Assert.Equal(affected.Id, linked.AppointmentId);

        var approval = await Client.PostAsJsonAsync($"{endpoint}/{leave.Id}/approve", new { });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, approval.StatusCode);
        Assert.Equal("LEAVE_HAS_AFFECTED_APPOINTMENTS", (await approval.Content.ReadFromJsonAsync<ApiErrorResponse>())?.ErrorCode);
    }

    private static Appointment Appointment(DateOnly date, long patientId, int hour, int minute, AppointmentStatus status)
    {
        var startTime = new TimeOnly(hour, minute);
        var slot = new AppointmentSlot { DoctorId = DoctorEntityId, SlotDate = date, StartTime = startTime, EndTime = startTime.AddMinutes(30) };
        return new Appointment
        {
            AppointmentCode = "LEAVE-" + Guid.NewGuid().ToString("N"),
            DoctorId = DoctorEntityId,
            SpecialtyId = SpecialtyEntityId,
            PatientId = patientId,
            AppointmentSlot = slot,
            AppointmentDate = date,
            StartTime = slot.StartTime,
            EndTime = slot.EndTime,
            Status = status
        };
    }
}
