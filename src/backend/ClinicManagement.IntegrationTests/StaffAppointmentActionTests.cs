using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ClinicManagement.Domain.Entities;
using ClinicManagement.Domain.Enums;
using ClinicManagement.Infrastructure.Identity;
using ClinicManagement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ClinicManagement.IntegrationTests;

public class StaffAppointmentActionTests(CustomWebApplicationFactory factory) : IntegrationTestBase(factory)
{
    private static int _fixtureNumber;

    private sealed record Fixture(DateOnly Date, long LeaveId, long OnLeaveDoctorId, long FreeDoctorId, long BusyDoctorId,
        long FacilityId, Appointment Appointment, AppointmentSlot FreeDoctorSlot, AppointmentSlot BusyDoctorSlot, AppointmentSlot LaterSlot)
    {
        public string Url(string action) => $"/api/v1/reception/appointments/{Appointment.Id}/{action}";
    }

    private static async Task<JsonElement> Body(HttpResponseMessage response)
    {
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.Clone();
    }

    private static string? ErrorCode(JsonElement body) => body.TryGetProperty("errorCode", out var code) ? code.GetString() : null;

    private async Task<Fixture> CreateFixture()
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var token = Guid.NewGuid().ToString("N");
        var date = new DateOnly(2084, 1, 6).AddDays(7 * Interlocked.Increment(ref _fixtureNumber));
        var specialty = new Specialty { SpecialtyCode = "SA-" + token, Name = "Khoa kiểm thử xử lý lịch", IsActive = true };
        var facility = new Facility { Code = "SA-" + token, Name = "Cơ sở kiểm thử xử lý lịch", IsActive = true };
        db.AddRange(specialty, facility);
        await db.SaveChangesAsync();
        var department = new Department { FacilityId = facility.Id, SpecialtyId = specialty.Id, Code = "SA-" + token, Name = "Khoa xử lý lịch", IsActive = true };
        db.Departments.Add(department);
        await db.SaveChangesAsync();

        async Task<Doctor> AddDoctor(string name)
        {
            var user = new ApplicationUser { Id = Guid.NewGuid(), UserName = $"{name}-{token}@test.com", Email = $"{name}-{token}@test.com", PhoneNumber = name + token[..8], FullName = "BS " + name, IsActive = true };
            db.Users.Add(user);
            var doctor = new Doctor { UserId = user.Id, IsActive = true };
            db.Doctors.Add(doctor);
            await db.SaveChangesAsync();
            db.DoctorSpecialties.Add(new DoctorSpecialty { DoctorId = doctor.Id, SpecialtyId = specialty.Id, IsPrimary = true });
            db.StaffFacilityAssignments.Add(new StaffFacilityAssignment { UserId = user.Id, FacilityId = facility.Id, DepartmentId = department.Id, Role = "Doctor", IsActive = true });
            db.DoctorWorkSchedules.Add(new DoctorWorkSchedule { DoctorId = doctor.Id, WorkDate = date, StartTime = new(8, 0), EndTime = new(12, 0), IsActive = true });
            return doctor;
        }

        var onLeave = await AddDoctor("nghi");
        var free = await AddDoctor("trong");
        var busy = await AddDoctor("ban");
        db.StaffFacilityAssignments.Add(new StaffFacilityAssignment { UserId = ReceptionistId, FacilityId = facility.Id, DepartmentId = department.Id, Role = "Receptionist", IsActive = true });
        var original = Slot(onLeave.Id, date, 9, 0, true);
        var later = Slot(onLeave.Id, date, 10, 30, false);
        var freeSlot = Slot(free.Id, date, 9, 0, false);
        var busySlot = Slot(busy.Id, date, 9, 0, false);
        db.AppointmentSlots.AddRange(original, later, freeSlot, busySlot);
        await db.SaveChangesAsync();
        var appointment = new Appointment
        {
            AppointmentCode = "SA-" + token, PatientId = Patient1EntityId, DoctorId = onLeave.Id, SpecialtyId = specialty.Id, FacilityId = facility.Id,
            AppointmentSlotId = original.Id, AppointmentDate = date, StartTime = original.StartTime, EndTime = original.EndTime,
            Status = AppointmentStatus.Confirmed, Reason = "Khám kiểm thử xử lý lịch"
        };
        db.Appointments.Add(appointment);
        var leave = new DoctorLeaveRequest { DoctorId = onLeave.Id, Reason = "Nghỉ kiểm thử", StartDateTime = date.ToDateTime(new(9, 0)), EndDateTime = date.ToDateTime(new(10, 0)) };
        db.DoctorLeaveRequests.AddRange(leave,
            new DoctorLeaveRequest { DoctorId = busy.Id, Reason = "Bác sĩ đích nghỉ", StartDateTime = date.ToDateTime(new(8, 0)), EndDateTime = date.ToDateTime(new(12, 0)) });
        await db.SaveChangesAsync();
        return new Fixture(date, leave.Id, onLeave.Id, free.Id, busy.Id, facility.Id, appointment, freeSlot, busySlot, later);
    }

    private static AppointmentSlot Slot(long doctorId, DateOnly date, int hour, int minute, bool booked)
    {
        var start = new TimeOnly(hour, minute);
        return new AppointmentSlot { DoctorId = doctorId, SlotDate = date, StartTime = start, EndTime = start.AddMinutes(30), IsBooked = booked };
    }

    private async Task<JsonElement> AffectedAppointment(long leaveId)
    {
        using var admin = await CreateAuthenticatedClientAsync("admin@test.com");
        var detail = await Body(await admin.GetAsync($"/api/v1/admin/leave-requests/{leaveId}"));
        return Assert.Single(detail.GetProperty("data").GetProperty("affectedAppointments").EnumerateArray());
    }

    private async Task<HttpResponseMessage> ApproveLeave(long leaveId)
    {
        using var admin = await CreateAuthenticatedClientAsync("admin@test.com");
        return await admin.PostAsJsonAsync($"/api/v1/admin/leave-requests/{leaveId}/approve", new { adminNote = "Đã xử lý lịch" });
    }

    [Fact]
    public async Task ReassignMovesAppointmentToFreeSameSpecialtyDoctorAndUnblocksLeaveApproval()
    {
        var fixture = await CreateFixture();
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await ApproveLeave(fixture.LeaveId)).StatusCode);
        Assert.False((await AffectedAppointment(fixture.LeaveId)).GetProperty("hasPendingChangeRequest").GetBoolean());
        await AuthenticateAsync("rec@test.com");

        var options = (await Body(await Client.GetAsync(fixture.Url("reassign-options")))).GetProperty("data").EnumerateArray().ToList();
        var option = Assert.Single(options);
        Assert.Equal(fixture.FreeDoctorId, option.GetProperty("doctorId").GetInt64());
        Assert.Equal(fixture.FreeDoctorSlot.Id, option.GetProperty("slotId").GetInt64());

        var response = await Client.PostAsJsonAsync(fixture.Url("reassign"), new { targetDoctorId = fixture.FreeDoctorId, note = "Bác sĩ nghỉ" });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var appointment = await db.Appointments.AsNoTracking().SingleAsync(a => a.Id == fixture.Appointment.Id);
        Assert.Equal(fixture.FreeDoctorId, appointment.DoctorId);
        Assert.Equal(fixture.FreeDoctorSlot.Id, appointment.AppointmentSlotId);
        Assert.Equal(AppointmentStatus.Confirmed, appointment.Status);
        Assert.False((await db.AppointmentSlots.AsNoTracking().SingleAsync(s => s.Id == fixture.Appointment.AppointmentSlotId)).IsBooked);
        Assert.True((await db.AppointmentSlots.AsNoTracking().SingleAsync(s => s.Id == fixture.FreeDoctorSlot.Id)).IsBooked);
        var id = fixture.Appointment.Id.ToString();
        Assert.True(await db.SystemAuditLogs.AnyAsync(log => log.Action == "ReassignAppointmentDoctor" && log.EntityId == id && log.UserId == ReceptionistId));
        Assert.True(await db.AppointmentHistories.AnyAsync(h => h.AppointmentId == fixture.Appointment.Id && h.Action == AppointmentHistoryAction.Rescheduled));
        Assert.True(await db.Notifications.AnyAsync(n => n.UserId == Patient1Id && n.RelatedEntityId == id && n.Type == NotificationType.Appointment
                                                         && n.DedupeKey!.StartsWith("appt_staff_reassign_")));

        Assert.Equal(HttpStatusCode.OK, (await ApproveLeave(fixture.LeaveId)).StatusCode);
        Assert.Equal(DoctorLeaveRequestStatus.Approved, (await db.DoctorLeaveRequests.AsNoTracking().SingleAsync(l => l.Id == fixture.LeaveId)).Status);
    }

    [Fact]
    public async Task ReassignRejectsDoctorOnLeaveOrWithoutFreeSlot()
    {
        var fixture = await CreateFixture();
        await AuthenticateAsync("rec@test.com");

        var onLeave = await Client.PostAsJsonAsync(fixture.Url("reassign"), new { targetDoctorId = fixture.BusyDoctorId });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, onLeave.StatusCode);
        Assert.Equal("DOCTOR_NOT_AVAILABLE", ErrorCode(await Body(onLeave)));

        var noSlot = await Client.PostAsJsonAsync(fixture.Url("reassign"), new { targetDoctorId = DoctorEntityId });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, noSlot.StatusCode);

        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.AppointmentSlots.Where(s => s.Id == fixture.FreeDoctorSlot.Id).ExecuteUpdateAsync(s => s.SetProperty(x => x.IsBooked, true));
        }
        Assert.Empty((await Body(await Client.GetAsync(fixture.Url("reassign-options")))).GetProperty("data").EnumerateArray());
        var taken = await Client.PostAsJsonAsync(fixture.Url("reassign"), new { targetDoctorId = fixture.FreeDoctorId });
        Assert.Equal(HttpStatusCode.Conflict, taken.StatusCode);
        Assert.Equal("TARGET_SLOT_ALREADY_BOOKED", ErrorCode(await Body(taken)));

        using var verify = Factory.Services.CreateScope();
        var appointment = await verify.ServiceProvider.GetRequiredService<AppDbContext>().Appointments.AsNoTracking().SingleAsync(a => a.Id == fixture.Appointment.Id);
        Assert.Equal(fixture.OnLeaveDoctorId, appointment.DoctorId);
        Assert.Equal(fixture.Appointment.AppointmentSlotId, appointment.AppointmentSlotId);
    }

    [Fact]
    public async Task RescheduleMovesToChosenSlotAndExpiresPendingPatientRequest()
    {
        var fixture = await CreateFixture();
        long requestId;
        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var request = new AppointmentChangeRequest
            {
                AppointmentId = fixture.Appointment.Id, RequestType = AppointmentChangeRequestType.Cancellation, Reason = "Bệnh nhân muốn hủy",
                OriginalAppointmentStatus = AppointmentStatus.Confirmed, RequestedByUserId = Patient1Id, CreatedAt = DateTime.UtcNow
            };
            db.AppointmentChangeRequests.Add(request);
            await db.Appointments.Where(a => a.Id == fixture.Appointment.Id).ExecuteUpdateAsync(a => a.SetProperty(x => x.Status, AppointmentStatus.PendingCancellation));
            await db.SaveChangesAsync();
            requestId = request.Id;
        }
        Assert.True((await AffectedAppointment(fixture.LeaveId)).GetProperty("hasPendingChangeRequest").GetBoolean());
        await AuthenticateAsync("rec@test.com");

        var slots = (await Body(await Client.GetAsync(fixture.Url($"reschedule-options?date={fixture.Date:yyyy-MM-dd}")))).GetProperty("data")
            .EnumerateArray().Select(slot => slot.GetProperty("slotId").GetInt64()).ToList();
        Assert.Contains(fixture.LaterSlot.Id, slots);
        Assert.Contains(fixture.FreeDoctorSlot.Id, slots);
        Assert.DoesNotContain(fixture.BusyDoctorSlot.Id, slots);
        Assert.DoesNotContain(fixture.Appointment.AppointmentSlotId, slots);

        var response = await Client.PostAsJsonAsync(fixture.Url("reschedule"), new { slotId = fixture.LaterSlot.Id });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var verify = Factory.Services.CreateScope();
        var verifyDb = verify.ServiceProvider.GetRequiredService<AppDbContext>();
        var appointment = await verifyDb.Appointments.AsNoTracking().SingleAsync(a => a.Id == fixture.Appointment.Id);
        Assert.Equal(fixture.LaterSlot.Id, appointment.AppointmentSlotId);
        Assert.Equal(new TimeOnly(10, 30), appointment.StartTime);
        Assert.Equal(AppointmentStatus.Confirmed, appointment.Status);
        var closed = await verifyDb.AppointmentChangeRequests.AsNoTracking().SingleAsync(r => r.Id == requestId);
        Assert.Equal(AppointmentChangeRequestStatus.Expired, closed.Status);
        Assert.Equal(ReceptionistId, closed.ProcessedByUserId);
        Assert.True((await verifyDb.AppointmentSlots.AsNoTracking().SingleAsync(s => s.Id == fixture.LaterSlot.Id)).IsBooked);
        Assert.False((await verifyDb.AppointmentSlots.AsNoTracking().SingleAsync(s => s.Id == fixture.Appointment.AppointmentSlotId)).IsBooked);
        var id = fixture.Appointment.Id.ToString();
        Assert.True(await verifyDb.SystemAuditLogs.AnyAsync(log => log.Action == "RescheduleAppointment" && log.EntityId == id && log.UserId == ReceptionistId));

        Assert.Equal(HttpStatusCode.OK, (await ApproveLeave(fixture.LeaveId)).StatusCode);
    }

    [Fact]
    public async Task CancelRequiresReasonThenReleasesSlotNotifiesPatientAndUnblocksLeave()
    {
        var fixture = await CreateFixture();
        await AuthenticateAsync("admin@test.com");

        var missing = await Client.PostAsJsonAsync(fixture.Url("cancel"), new { reason = "   " });
        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);

        var response = await Client.PostAsJsonAsync(fixture.Url("cancel"), new { reason = "Bác sĩ nghỉ" });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var appointment = await db.Appointments.AsNoTracking().SingleAsync(a => a.Id == fixture.Appointment.Id);
        Assert.Equal(AppointmentStatus.Cancelled, appointment.Status);
        Assert.False((await db.AppointmentSlots.AsNoTracking().SingleAsync(s => s.Id == fixture.Appointment.AppointmentSlotId)).IsBooked);
        var id = fixture.Appointment.Id.ToString();
        Assert.True(await db.SystemAuditLogs.AnyAsync(log => log.Action == "CancelAppointment" && log.EntityId == id && log.UserId == AdminId
                                                             && log.Description!.Contains("Bác sĩ nghỉ")));
        Assert.True(await db.AppointmentHistories.AnyAsync(h => h.AppointmentId == fixture.Appointment.Id && h.Action == AppointmentHistoryAction.Cancelled
                                                                && h.Note!.Contains("Bác sĩ nghỉ")));
        var notice = await db.Notifications.AsNoTracking().SingleAsync(n => n.UserId == Patient1Id && n.RelatedEntityId == id);
        Assert.Contains("Bác sĩ nghỉ", notice.Message);

        var again = await Client.PostAsJsonAsync(fixture.Url("cancel"), new { reason = "Bác sĩ nghỉ" });
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await ApproveLeave(fixture.LeaveId)).StatusCode);
    }

    [Theory]
    [InlineData("pat1@test.com")]
    [InlineData("doc@test.com")]
    public async Task PatientsAndDoctorsCannotUseStaffAppointmentActions(string account)
    {
        var fixture = await CreateFixture();
        await AuthenticateAsync(account);
        var responses = new[]
        {
            await Client.GetAsync(fixture.Url("reassign-options")),
            await Client.GetAsync(fixture.Url($"reschedule-options?date={fixture.Date:yyyy-MM-dd}")),
            await Client.PostAsJsonAsync(fixture.Url("reassign"), new { targetDoctorId = fixture.FreeDoctorId }),
            await Client.PostAsJsonAsync(fixture.Url("reschedule"), new { slotId = fixture.LaterSlot.Id }),
            await Client.PostAsJsonAsync(fixture.Url("cancel"), new { reason = "Bác sĩ nghỉ" })
        };
        Assert.All(responses, response => Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode));

        using var scope = Factory.Services.CreateScope();
        var appointment = await scope.ServiceProvider.GetRequiredService<AppDbContext>().Appointments.AsNoTracking().SingleAsync(a => a.Id == fixture.Appointment.Id);
        Assert.Equal(AppointmentStatus.Confirmed, appointment.Status);
        Assert.Equal(fixture.Appointment.AppointmentSlotId, appointment.AppointmentSlotId);
    }

    [Fact]
    public async Task ConcurrentReschedulesIntoTheSameSlotBookItOnce()
    {
        var fixture = await CreateFixture();
        Appointment second;
        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var slot = Slot(fixture.OnLeaveDoctorId, fixture.Date, 9, 30, true);
            db.AppointmentSlots.Add(slot);
            await db.SaveChangesAsync();
            second = new Appointment
            {
                AppointmentCode = "SA2-" + Guid.NewGuid().ToString("N"), PatientId = Patient2EntityId, DoctorId = fixture.OnLeaveDoctorId,
                SpecialtyId = fixture.Appointment.SpecialtyId, FacilityId = fixture.FacilityId, AppointmentSlotId = slot.Id,
                AppointmentDate = fixture.Date, StartTime = slot.StartTime, EndTime = slot.EndTime, Status = AppointmentStatus.Confirmed
            };
            db.Appointments.Add(second);
            await db.SaveChangesAsync();
        }
        using var first = await CreateAuthenticatedClientAsync("rec@test.com");
        using var other = await CreateAuthenticatedClientAsync("admin@test.com");

        var results = await Task.WhenAll(
            first.PostAsJsonAsync(fixture.Url("reschedule"), new { slotId = fixture.LaterSlot.Id }),
            other.PostAsJsonAsync($"/api/v1/reception/appointments/{second.Id}/reschedule", new { slotId = fixture.LaterSlot.Id }));

        Assert.Single(results, response => response.StatusCode == HttpStatusCode.OK);
        Assert.Single(results, response => response.StatusCode == HttpStatusCode.Conflict);
        using var verify = Factory.Services.CreateScope();
        var holders = await verify.ServiceProvider.GetRequiredService<AppDbContext>().Appointments.AsNoTracking()
            .CountAsync(a => a.AppointmentSlotId == fixture.LaterSlot.Id);
        Assert.Equal(1, holders);
    }
}
