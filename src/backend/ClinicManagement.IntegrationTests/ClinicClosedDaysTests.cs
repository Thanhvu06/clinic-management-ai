using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ClinicManagement.Application.Appointments.Interfaces;
using ClinicManagement.Application.Common.Exceptions;
using ClinicManagement.Application.Schedules;
using ClinicManagement.Application.Schedules.DTOs;
using ClinicManagement.Application.Schedules.Interfaces;
using ClinicManagement.Domain.Entities;
using ClinicManagement.Domain.Enums;
using ClinicManagement.Infrastructure.Common;
using ClinicManagement.Infrastructure.Persistence;
using ClinicManagement.Infrastructure.Schedules;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ClinicManagement.IntegrationTests;

public class ClinicClosedDaysTests
{
    private static readonly DateTime FixedUtc = new(2027, 1, 11, 2, 0, 0, DateTimeKind.Utc); // 2027-01-11 09:00 VN (Monday)
    private static readonly DateOnly FixedToday = new(2027, 1, 11);

    private static async Task<string> LoginAsync(HttpClient client, string email)
    {
        var response = await client.PostAsJsonAsync("/api/v1/auth/login", new { emailOrPhone = email, password = "Demo@12345" });
        var raw = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"Login failed for {email}: {response.StatusCode} {raw}");
        using var doc = JsonDocument.Parse(raw);
        return doc.RootElement.GetProperty("data").GetProperty("accessToken").GetString()!;
    }

    private static async Task<HttpClient> ClientForAsync(FixedSeedWebApplicationFactory factory, string? email = null)
    {
        var client = factory.CreateClient();
        if (!string.IsNullOrEmpty(email))
        {
            var token = await LoginAsync(client, email);
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }
        return client;
    }

    private static async Task<(Doctor doctor, long specialtyId, long facilityId, Patient patient)> SeedAndLoadActorsAsync(IServiceProvider services)
    {
        await DevelopmentDataSeeder.SeedMasterDataAsync(services);
        var db = services.GetRequiredService<AppDbContext>();
        var doctorUser = await db.Users.SingleAsync(u => u.Email == "doctor@cliniccare.local");
        var doctor = await db.Doctors.Include(d => d.DoctorSpecialties).SingleAsync(d => d.UserId == doctorUser.Id);
        var specialtyId = doctor.DoctorSpecialties.Single(ds => ds.IsPrimary).SpecialtyId;
        var facilityId = (await db.Facilities.SingleAsync(f => f.Code == "CS01")).Id;
        var patient = await db.Patients.SingleAsync(p => p.Email == "patient@cliniccare.local");
        return (doctor, specialtyId, facilityId, patient);
    }

    private static async Task<AppointmentSlot> CreateShiftAndSlotAsync(AppDbContext db, long doctorId, DateOnly date, int hour, int minute = 0)
    {
        var start = new TimeOnly(hour, minute);
        var end = start.AddMinutes(30);
        if (!await db.DoctorWorkSchedules.AnyAsync(s => s.DoctorId == doctorId && s.WorkDate == date && s.IsActive && s.StartTime <= start && s.EndTime >= end))
        {
            db.DoctorWorkSchedules.Add(new DoctorWorkSchedule
            {
                DoctorId = doctorId,
                WorkDate = date,
                StartTime = new TimeOnly(8, 0),
                EndTime = new TimeOnly(17, 0),
                IsActive = true
            });
        }
        var slot = new AppointmentSlot
        {
            DoctorId = doctorId,
            SlotDate = date,
            StartTime = start,
            EndTime = end,
            IsBooked = false
        };
        db.AppointmentSlots.Add(slot);
        await db.SaveChangesAsync();
        return slot;
    }

    [Fact]
    public async Task DirectBooking_AddAndDeleteClosedDay_BlocksThenRestoresExistingSlotsWithoutMutatingThem()
    {
        using var factory = new FixedSeedWebApplicationFactory(FixedUtc);
        using var scope = factory.Services.CreateScope();
        var (doctor, specialtyId, facilityId, _) = await SeedAndLoadActorsAsync(scope.ServiceProvider);
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var closedDate = FixedToday.AddDays(3); // 2027-01-14 (Thu)
        var openDate = FixedToday.AddDays(4);   // 2027-01-15 (Fri)
        var closedSlot = await CreateShiftAndSlotAsync(db, doctor.Id, closedDate, 9);
        var openSlot = await CreateShiftAndSlotAsync(db, doctor.Id, openDate, 9);

        using var admin = await ClientForAsync(factory, "admin@cliniccare.local");
        var createRes = await admin.PostAsJsonAsync("/api/v1/admin/closed-days", new
        {
            fromDate = closedDate.ToString("yyyy-MM-dd"),
            reason = "Bảo trì điện toàn phòng khám"
        });
        Assert.Equal(HttpStatusCode.Created, createRes.StatusCode);
        using var createDoc = JsonDocument.Parse(await createRes.Content.ReadAsStringAsync());
        var closedDayId = createDoc.RootElement.GetProperty("data").GetProperty("createdDays")[0].GetProperty("id").GetInt64();

        // Direct booking API with slotId of closed day must fail with CLINIC_CLOSED and exact Vietnamese message.
        using var patient = await ClientForAsync(factory, "patient@cliniccare.local");
        var bookRes = await patient.PostAsJsonAsync("/api/v1/appointments", new
        {
            doctorId = doctor.Id,
            specialtyId,
            facilityId,
            appointmentSlotId = closedSlot.Id,
            reason = "Khám kiểm tra sức khỏe định kỳ"
        });
        var bookBody = await bookRes.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.UnprocessableEntity, bookRes.StatusCode);
        using var bookDoc = JsonDocument.Parse(bookBody);
        Assert.Equal(ClinicClosedDayMessages.ErrorCode, bookDoc.RootElement.GetProperty("errorCode").GetString());
        Assert.Equal(
            "Phòng khám nghỉ ngày 14/01/2027 (Bảo trì điện toàn phòng khám). Bạn vui lòng chọn ngày khác.",
            bookDoc.RootElement.GetProperty("message").GetString());

        // Public available-slots & doctor availability & specialty recommended-doctors must skip closed date.
        var slotsRes = await patient.GetAsync($"/api/v1/doctors/{doctor.Id}/available-slots?fromDate={closedDate:yyyy-MM-dd}&toDate={openDate:yyyy-MM-dd}&specialtyId={specialtyId}");
        Assert.Equal(HttpStatusCode.OK, slotsRes.StatusCode);
        using var slotsDoc = JsonDocument.Parse(await slotsRes.Content.ReadAsStringAsync());
        var returnedSlots = slotsDoc.RootElement.GetProperty("data").EnumerateArray().ToList();
        Assert.DoesNotContain(returnedSlots, s => s.GetProperty("slotId").GetInt64() == closedSlot.Id);
        Assert.Contains(returnedSlots, s => s.GetProperty("slotId").GetInt64() == openSlot.Id);

        var recRes = await patient.GetAsync($"/api/v1/specialties/{specialtyId}/recommended-doctors?fromDate={closedDate:yyyy-MM-dd}&days=5");
        Assert.Equal(HttpStatusCode.OK, recRes.StatusCode);
        using var recDoc = JsonDocument.Parse(await recRes.Content.ReadAsStringAsync());
        var docRec = recDoc.RootElement.GetProperty("data").EnumerateArray().Single(d => d.GetProperty("doctorId").GetInt64() == doctor.Id);
        Assert.StartsWith(openDate.ToString("yyyy-MM-dd"), docRec.GetProperty("earliestAvailableSlot").GetString());

        // Existing slot row in DB must NOT be deleted or modified.
        db.ChangeTracker.Clear();
        var untouchedSlot = await db.AppointmentSlots.AsNoTracking().SingleAsync(s => s.Id == closedSlot.Id);
        Assert.False(untouchedSlot.IsBooked);

        // Delete closed day -> slots reappear and booking succeeds.
        var deleteRes = await admin.DeleteAsync($"/api/v1/admin/closed-days/{closedDayId}");
        Assert.Equal(HttpStatusCode.OK, deleteRes.StatusCode);

        var slotsAfterDelete = await patient.GetAsync($"/api/v1/doctors/{doctor.Id}/available-slots?fromDate={closedDate:yyyy-MM-dd}&toDate={closedDate:yyyy-MM-dd}&specialtyId={specialtyId}");
        using var afterDoc = JsonDocument.Parse(await slotsAfterDelete.Content.ReadAsStringAsync());
        Assert.Contains(afterDoc.RootElement.GetProperty("data").EnumerateArray(), s => s.GetProperty("slotId").GetInt64() == closedSlot.Id);

        var bookAfterDelete = await patient.PostAsJsonAsync("/api/v1/appointments", new
        {
            doctorId = doctor.Id,
            specialtyId,
            facilityId,
            appointmentSlotId = closedSlot.Id,
            reason = "Khám kiểm tra sức khỏe định kỳ"
        });
        Assert.Equal(HttpStatusCode.Created, bookAfterDelete.StatusCode);

        // Audit logs must record both CreateClinicClosedDay and DeleteClinicClosedDay.
        var auditActions = await db.SystemAuditLogs.AsNoTracking()
            .Where(l => l.EntityName == nameof(ClinicClosedDay))
            .Select(l => l.Action)
            .ToListAsync();
        Assert.Contains(UserActionAudit.CreateClinicClosedDay, auditActions);
        Assert.Contains(UserActionAudit.DeleteClinicClosedDay, auditActions);
    }

    [Fact]
    public async Task Reschedule_ApproveReschedule_StaffReschedule_Revisit_And_Wizard_BlockClosedDays_WhileWalkInAndCheckInUnchanged()
    {
        using var factory = new FixedSeedWebApplicationFactory(FixedUtc);
        using var scope = factory.Services.CreateScope();
        var (doctor, specialtyId, facilityId, patient) = await SeedAndLoadActorsAsync(scope.ServiceProvider);
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var closedDate = FixedToday.AddDays(3); // 2027-01-14
        var openDate = FixedToday.AddDays(4);   // 2027-01-15
        var closedSlot1 = await CreateShiftAndSlotAsync(db, doctor.Id, closedDate, 9);
        var closedSlot2 = await CreateShiftAndSlotAsync(db, doctor.Id, closedDate, 10);
        var openSlot1 = await CreateShiftAndSlotAsync(db, doctor.Id, openDate, 9);
        var openSlot2 = await CreateShiftAndSlotAsync(db, doctor.Id, openDate, 10);
        var todaySlot = await CreateShiftAndSlotAsync(db, doctor.Id, FixedToday, 10);

        // Existing confirmed appointment on openDate for reschedule tests
        openSlot1.IsBooked = true;
        var confirmedAppt = new Appointment
        {
            AppointmentCode = "APT-CLOSED-01",
            PatientId = patient.Id,
            DoctorId = doctor.Id,
            SpecialtyId = specialtyId,
            FacilityId = facilityId,
            AppointmentSlotId = openSlot1.Id,
            AppointmentDate = openSlot1.SlotDate,
            StartTime = openSlot1.StartTime,
            EndTime = openSlot1.EndTime,
            Reason = "Khám định kỳ ban đầu",
            Status = AppointmentStatus.Confirmed
        };
        // Completed appointment for revisit tests
        openSlot2.IsBooked = true;
        var completedAppt = new Appointment
        {
            AppointmentCode = "APT-CLOSED-02",
            PatientId = patient.Id,
            DoctorId = doctor.Id,
            SpecialtyId = specialtyId,
            FacilityId = facilityId,
            AppointmentSlotId = openSlot2.Id,
            AppointmentDate = openSlot2.SlotDate,
            StartTime = openSlot2.StartTime,
            EndTime = openSlot2.EndTime,
            Reason = "Khám trước khi tái khám",
            Status = AppointmentStatus.Completed
        };
        // Existing confirmed appointment on today (we will also mark today closed after creating it to verify check-in/walk-in still work!)
        todaySlot.IsBooked = true;
        var todayAppt = new Appointment
        {
            AppointmentCode = "APT-TODAY-01",
            PatientId = patient.Id,
            DoctorId = doctor.Id,
            SpecialtyId = specialtyId,
            FacilityId = facilityId,
            AppointmentSlotId = todaySlot.Id,
            AppointmentDate = todaySlot.SlotDate,
            StartTime = todaySlot.StartTime,
            EndTime = todaySlot.EndTime,
            Reason = "Lịch hẹn đã đặt trước khi đóng ngày",
            Status = AppointmentStatus.Confirmed
        };
        db.Appointments.AddRange(confirmedAppt, completedAppt, todayAppt);
        await db.SaveChangesAsync();

        // Submit reschedule request BEFORE closedDate is marked closed (to test approve-reschedule guard!)
        using var patClient = await ClientForAsync(factory, "patient@cliniccare.local");
        var pendingReschedRes = await patClient.PostAsJsonAsync($"/api/v1/appointments/{confirmedAppt.Id}/reschedule-requests", new
        {
            requestedSlotId = closedSlot2.Id,
            reason = "Xin đổi sang ngày 14/01 trước khi nghỉ"
        });
        Assert.Equal(HttpStatusCode.OK, pendingReschedRes.StatusCode);
        using var pendingReschedDoc = JsonDocument.Parse(await pendingReschedRes.Content.ReadAsStringAsync());
        var changeRequestId = pendingReschedDoc.RootElement.GetProperty("data").GetProperty("id").GetInt64();

        // Create revisit request BEFORE closedDate is marked closed (to test patient accept-revisit guard!)
        var revisitReq = new RevisitRequest
        {
            AppointmentId = completedAppt.Id,
            PatientId = patient.Id,
            DoctorId = doctor.Id,
            SuggestedDate = closedDate,
            Note = "Tái khám theo dõi",
            Status = RevisitRequestStatus.PendingPatientResponse
        };
        db.RevisitRequests.Add(revisitReq);
        await db.SaveChangesAsync();

        // Now Admin marks closedDate as a clinic closed day.
        var adminUser = await db.Users.SingleAsync(u => u.Email == "admin@cliniccare.local");
        db.ClinicClosedDays.Add(new ClinicClosedDay
        {
            ClosedDate = closedDate,
            Reason = "Nghỉ lễ toàn phòng khám",
            CreatedByUserId = adminUser.Id,
            CreatedAtUtc = FixedUtc
        });
        await db.SaveChangesAsync();

        var expectedMessage = "Phòng khám nghỉ ngày 14/01/2027 (Nghỉ lễ toàn phòng khám). Bạn vui lòng chọn ngày khác.";

        // 1) Approve pending reschedule to closedDate -> 422 CLINIC_CLOSED
        using var recClient = await ClientForAsync(factory, "reception@cliniccare.local");
        var approveRes = await recClient.PostAsJsonAsync($"/api/v1/reception/change-requests/{changeRequestId}/approve-reschedule", new { note = "Duyệt" });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, approveRes.StatusCode);
        using var approveDoc = JsonDocument.Parse(await approveRes.Content.ReadAsStringAsync());
        Assert.Equal(ClinicClosedDayMessages.ErrorCode, approveDoc.RootElement.GetProperty("errorCode").GetString());
        Assert.Equal(expectedMessage, approveDoc.RootElement.GetProperty("message").GetString());

        // Reject pending request so we can test CreateRescheduleRequest directly on closedDate
        var rejectRes = await recClient.PostAsJsonAsync($"/api/v1/reception/change-requests/{changeRequestId}/reject", new { reason = "Ngày nghỉ" });
        Assert.Equal(HttpStatusCode.OK, rejectRes.StatusCode);

        // 2) Patient CreateRescheduleRequest to closedDate -> 422 CLINIC_CLOSED
        var createReschedRes = await patClient.PostAsJsonAsync($"/api/v1/appointments/{confirmedAppt.Id}/reschedule-requests", new
        {
            requestedSlotId = closedSlot1.Id,
            reason = "Đổi sang ngày nghỉ phòng khám"
        });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, createReschedRes.StatusCode);
        using var createReschedDoc = JsonDocument.Parse(await createReschedRes.Content.ReadAsStringAsync());
        Assert.Equal(ClinicClosedDayMessages.ErrorCode, createReschedDoc.RootElement.GetProperty("errorCode").GetString());
        Assert.Equal(expectedMessage, createReschedDoc.RootElement.GetProperty("message").GetString());

        // 3) Staff reschedule options empty & Staff reschedule POST -> 422 CLINIC_CLOSED
        var staffOptsRes = await recClient.GetAsync($"/api/v1/reception/appointments/{confirmedAppt.Id}/reschedule-options?date={closedDate:yyyy-MM-dd}");
        Assert.Equal(HttpStatusCode.OK, staffOptsRes.StatusCode);
        using var staffOptsDoc = JsonDocument.Parse(await staffOptsRes.Content.ReadAsStringAsync());
        Assert.Empty(staffOptsDoc.RootElement.GetProperty("data").EnumerateArray());

        var staffReschedRes = await recClient.PostAsJsonAsync($"/api/v1/reception/appointments/{confirmedAppt.Id}/reschedule", new
        {
            slotId = closedSlot1.Id,
            note = "Lễ tân đổi sang ngày nghỉ"
        });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, staffReschedRes.StatusCode);
        using var staffReschedDoc = JsonDocument.Parse(await staffReschedRes.Content.ReadAsStringAsync());
        Assert.Equal(ClinicClosedDayMessages.ErrorCode, staffReschedDoc.RootElement.GetProperty("errorCode").GetString());
        Assert.Equal(expectedMessage, staffReschedDoc.RootElement.GetProperty("message").GetString());

        // 4) Patient AcceptRevisitRequest to closedDate -> 422 CLINIC_CLOSED
        var acceptRevisitRes = await patClient.PostAsJsonAsync($"/api/v1/revisit-requests/{revisitReq.Id}/accept", new
        {
            targetSlotId = closedSlot1.Id,
            reason = "Tái khám theo đề xuất của bác sĩ"
        });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, acceptRevisitRes.StatusCode);
        using var acceptRevisitDoc = JsonDocument.Parse(await acceptRevisitRes.Content.ReadAsStringAsync());
        Assert.Equal(ClinicClosedDayMessages.ErrorCode, acceptRevisitDoc.RootElement.GetProperty("errorCode").GetString());
        Assert.Equal(expectedMessage, acceptRevisitDoc.RootElement.GetProperty("message").GetString());

        // 5) Doctor CreateRevisitRequest on closedDate -> 422 CLINIC_CLOSED
        revisitReq.Status = RevisitRequestStatus.Rejected;
        await db.SaveChangesAsync();
        using var docClient = await ClientForAsync(factory, "doctor@cliniccare.local");
        var docRevisitRes = await docClient.PostAsJsonAsync($"/api/v1/doctor/appointments/{completedAppt.Id}/revisit-requests", new
        {
            suggestedDate = closedDate.ToString("yyyy-MM-dd"),
            note = "Tái khám kiểm tra"
        });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, docRevisitRes.StatusCode);
        using var docRevisitDoc = JsonDocument.Parse(await docRevisitRes.Content.ReadAsStringAsync());
        Assert.Equal(ClinicClosedDayMessages.ErrorCode, docRevisitDoc.RootElement.GetProperty("errorCode").GetString());
        Assert.Equal(expectedMessage, docRevisitDoc.RootElement.GetProperty("message").GetString());

        // 6) AI Booking Wizard does not offer closedDate
        var wizardRes = await patClient.PostAsJsonAsync("/api/v1/ai/booking-wizard", new
        {
            step = "start",
            sessionId = "sess_closed_day_wizard_01",
            specialtyId,
            doctorId = doctor.Id
        });
        Assert.Equal(HttpStatusCode.OK, wizardRes.StatusCode);
        using var wizardDoc = JsonDocument.Parse(await wizardRes.Content.ReadAsStringAsync());
        var wizardOptions = wizardDoc.RootElement.GetProperty("data").GetProperty("options").EnumerateArray()
            .Select(o => o.GetProperty("label").GetString() ?? "").ToList();
        Assert.DoesNotContain(wizardOptions, label => label.Contains("14/01/2027"));

        // 7) Walk-in and existing booked appointment check-in remain unchanged even if today is marked closed!
        db.ClinicClosedDays.Add(new ClinicClosedDay
        {
            ClosedDate = FixedToday,
            Reason = "Nghỉ đột xuất chiều",
            CreatedByUserId = adminUser.Id,
            CreatedAtUtc = FixedUtc
        });
        await db.SaveChangesAsync();

        var checkInRes = await recClient.PostAsJsonAsync($"/api/v1/reception/appointments/{todayAppt.Id}/check-in", new { });
        Assert.Equal(HttpStatusCode.OK, checkInRes.StatusCode);

        var departmentId = await db.Departments.Where(d => d.FacilityId == facilityId && d.SpecialtyId == specialtyId && d.IsActive).Select(d => d.Id).FirstAsync();
        var walkInRes = await recClient.PostAsJsonAsync("/api/v1/reception/walk-in", new
        {
            fullName = "Khách Vãng Lai Ngày Nghỉ",
            phoneNumber = "0912345678",
            gender = Gender.Male,
            dateOfBirth = "1992-05-10",
            facilityId,
            departmentId,
            chiefComplaint = "Đau bụng đột ngột đến trực tiếp"
        });
        var walkInBody = await walkInRes.Content.ReadAsStringAsync();
        Assert.True(walkInRes.StatusCode == HttpStatusCode.OK, $"Walk-in failed: {walkInRes.StatusCode} {walkInBody}");
    }

    [Fact]
    public async Task TwentyFourSevenMode_ClosedDayStillBlocksSlotsAndBooking()
    {
        using var parent = new FixedSeedWebApplicationFactory(FixedUtc);
        using var factory = parent.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.Configure<ClinicOperatingHoursOptions>(options => options.Mode = "TwentyFourSeven");
        }));

        using var scope = factory.Services.CreateScope();
        var (doctor, specialtyId, facilityId, patient) = await SeedAndLoadActorsAsync(scope.ServiceProvider);
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var closedDate = FixedToday.AddDays(6); // Sunday 2027-01-17 (open in 24/7 mode!)
        var slot = await CreateShiftAndSlotAsync(db, doctor.Id, closedDate, 10);
        var adminUser = await db.Users.SingleAsync(u => u.Email == "admin@cliniccare.local");

        db.ClinicClosedDays.Add(new ClinicClosedDay
        {
            ClosedDate = closedDate,
            Reason = "Bảo trì hệ thống 24/7",
            CreatedByUserId = adminUser.Id,
            CreatedAtUtc = FixedUtc
        });
        await db.SaveChangesAsync();

        var availability = scope.ServiceProvider.GetRequiredService<IAppointmentAvailabilityPolicy>();
        var eval = await availability.EvaluateSlotAvailabilityAsync(new SlotAvailabilityRequest
        {
            SlotId = slot.Id,
            DoctorId = doctor.Id,
            SpecialtyId = specialtyId,
            PatientId = patient.Id
        });
        Assert.False(eval.IsAvailable);
        Assert.Equal(ClinicClosedDayMessages.ErrorCode, eval.ReasonCode);
        Assert.Equal("Phòng khám nghỉ ngày 17/01/2027 (Bảo trì hệ thống 24/7). Bạn vui lòng chọn ngày khác.", eval.FailureReason);

        var batch = await availability.GetAvailableSlotsAsync(new BatchSlotAvailabilityRequest
        {
            DoctorId = doctor.Id,
            SpecialtyId = specialtyId,
            FromDate = closedDate,
            ToDate = closedDate
        });
        Assert.Empty(batch);

        // Verify ClinicOperatingHoursPolicy.IsOpen stays pure (does NOT query DB).
        Assert.True(db.OperatingHours.IsOpen(closedDate));
    }

    [Fact]
    public async Task ScheduleService_DoesNotCreateSlotsOnClosedDay_AndReportsSkippedDate()
    {
        using var factory = new FixedSeedWebApplicationFactory(FixedUtc);
        using var scope = factory.Services.CreateScope();
        var (doctor, _, _, _) = await SeedAndLoadActorsAsync(scope.ServiceProvider);
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var closedDate = FixedToday.AddDays(5); // 2027-01-16
        var adminUser = await db.Users.SingleAsync(u => u.Email == "admin@cliniccare.local");

        // Pre-existing work schedule BEFORE closed day is configured
        var preExistingSchedule = new DoctorWorkSchedule
        {
            DoctorId = doctor.Id,
            WorkDate = closedDate,
            StartTime = new TimeOnly(8, 0),
            EndTime = new TimeOnly(11, 30),
            IsActive = true
        };
        db.DoctorWorkSchedules.Add(preExistingSchedule);
        db.ClinicClosedDays.Add(new ClinicClosedDay
        {
            ClosedDate = closedDate,
            Reason = "Nghỉ nội bộ",
            CreatedByUserId = adminUser.Id,
            CreatedAtUtc = FixedUtc
        });
        await db.SaveChangesAsync();

        var scheduleService = scope.ServiceProvider.GetRequiredService<IScheduleService>();

        // 1) GenerateSlotsAsync on existing schedule skips closed day and creates 0 slots.
        var genResult = await scheduleService.GenerateSlotsAsync(preExistingSchedule.Id);
        Assert.Equal(0, genResult.CreatedCount);
        Assert.Contains(closedDate, genResult.SkippedClosedDates);
        Assert.Contains("16/01/2027", genResult.Message);
        Assert.False(await db.AppointmentSlots.AnyAsync(s => s.DoctorId == doctor.Id && s.SlotDate == closedDate));

        // 2) CreateWorkScheduleAsync on closed day rejects with CLINIC_CLOSED and names the date.
        var createEx = await Assert.ThrowsAsync<BusinessException>(() =>
            scheduleService.CreateWorkScheduleAsync(doctor.Id, new CreateWorkScheduleRequest
            {
                WorkDate = closedDate,
                StartTime = new TimeOnly(13, 30),
                EndTime = new TimeOnly(17, 0)
            }));
        Assert.Equal(ClinicClosedDayMessages.ErrorCode, createEx.ErrorCode);
        Assert.Contains("16/01/2027", createEx.Message);
    }

    [Fact]
    public async Task AdminClosedDays_AffectedAppointmentsConfirmation_DoesNotAutoCancel_AndHandlesDuplicatesPastRangeValidation()
    {
        using var factory = new FixedSeedWebApplicationFactory(FixedUtc);
        using var scope = factory.Services.CreateScope();
        var (doctor, specialtyId, facilityId, patient) = await SeedAndLoadActorsAsync(scope.ServiceProvider);
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var targetDate = FixedToday.AddDays(3); // 2027-01-14
        var slot = await CreateShiftAndSlotAsync(db, doctor.Id, targetDate, 9);
        slot.IsBooked = true;
        var appt = new Appointment
        {
            AppointmentCode = "APT-AFF-01",
            PatientId = patient.Id,
            DoctorId = doctor.Id,
            SpecialtyId = specialtyId,
            FacilityId = facilityId,
            AppointmentSlotId = slot.Id,
            AppointmentDate = targetDate,
            StartTime = slot.StartTime,
            EndTime = slot.EndTime,
            Reason = "Khám đã đặt trước ngày nghỉ",
            Status = AppointmentStatus.Confirmed
        };
        db.Appointments.Add(appt);
        await db.SaveChangesAsync();

        using var admin = await ClientForAsync(factory, "admin@cliniccare.local");

        // 1) Past date rejected
        var pastRes = await admin.PostAsJsonAsync("/api/v1/admin/closed-days", new
        {
            fromDate = FixedToday.AddDays(-1).ToString("yyyy-MM-dd"),
            reason = "Quá khứ"
        });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, pastRes.StatusCode);

        // 2) Range > 15 days rejected
        var tooLongRes = await admin.PostAsJsonAsync("/api/v1/admin/closed-days", new
        {
            fromDate = FixedToday.AddDays(20).ToString("yyyy-MM-dd"),
            toDate = FixedToday.AddDays(35).ToString("yyyy-MM-dd"), // 16 days
            reason = "Nghỉ quá dài"
        });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, tooLongRes.StatusCode);

        // 3) Day with existing appointment without confirmation -> returns affected list, does NOT save, does NOT cancel
        var unconfirmedRes = await admin.PostAsJsonAsync("/api/v1/admin/closed-days", new
        {
            fromDate = targetDate.ToString("yyyy-MM-dd"),
            reason = "Nghỉ kiểm kê",
            confirmAffectedAppointments = false
        });
        Assert.Equal(HttpStatusCode.OK, unconfirmedRes.StatusCode);
        using var unconfirmedDoc = JsonDocument.Parse(await unconfirmedRes.Content.ReadAsStringAsync());
        var unconfirmedData = unconfirmedDoc.RootElement.GetProperty("data");
        Assert.False(unconfirmedData.GetProperty("saved").GetBoolean());
        Assert.True(unconfirmedData.GetProperty("requiresConfirmation").GetBoolean());
        Assert.Equal(1, unconfirmedData.GetProperty("affectedAppointmentsCount").GetInt32());
        Assert.Equal("APT-AFF-01", unconfirmedData.GetProperty("affectedAppointments")[0].GetProperty("appointmentCode").GetString());
        Assert.False(await db.ClinicClosedDays.AnyAsync(c => c.ClosedDate == targetDate));

        // 4) With confirmation -> saves closed day, STILL does NOT cancel appointment!
        var confirmedRes = await admin.PostAsJsonAsync("/api/v1/admin/closed-days", new
        {
            fromDate = targetDate.ToString("yyyy-MM-dd"),
            reason = "Nghỉ kiểm kê",
            confirmAffectedAppointments = true
        });
        Assert.Equal(HttpStatusCode.Created, confirmedRes.StatusCode);
        using var confirmedDoc = JsonDocument.Parse(await confirmedRes.Content.ReadAsStringAsync());
        var createdId = confirmedDoc.RootElement.GetProperty("data").GetProperty("createdDays")[0].GetProperty("id").GetInt64();

        db.ChangeTracker.Clear();
        var reloadedAppt = await db.Appointments.AsNoTracking().SingleAsync(a => a.Id == appt.Id);
        Assert.Equal(AppointmentStatus.Confirmed, reloadedAppt.Status);

        // Affected appointments endpoint lists it for staff handling
        var affectedRes = await admin.GetAsync($"/api/v1/admin/closed-days/{createdId}/affected-appointments");
        Assert.Equal(HttpStatusCode.OK, affectedRes.StatusCode);
        using var affectedDoc = JsonDocument.Parse(await affectedRes.Content.ReadAsStringAsync());
        Assert.Single(affectedDoc.RootElement.GetProperty("data").EnumerateArray());

        // 5) Duplicate date -> 409 Conflict (NOT 500!)
        var duplicateRes = await admin.PostAsJsonAsync("/api/v1/admin/closed-days", new
        {
            fromDate = targetDate.ToString("yyyy-MM-dd"),
            reason = "Trùng ngày nghỉ"
        });
        Assert.Equal(HttpStatusCode.Conflict, duplicateRes.StatusCode);
        using var dupDoc = JsonDocument.Parse(await duplicateRes.Content.ReadAsStringAsync());
        Assert.Equal("CLINIC_CLOSED_DAY_DUPLICATE", dupDoc.RootElement.GetProperty("errorCode").GetString());

        // 6) Public endpoint returns days within 14-day window only
        var farDate = FixedToday.AddDays(20);
        var farRes = await admin.PostAsJsonAsync("/api/v1/admin/closed-days", new
        {
            fromDate = farDate.ToString("yyyy-MM-dd"),
            reason = "Nghỉ xa"
        });
        Assert.Equal(HttpStatusCode.Created, farRes.StatusCode);

        using var anon = await ClientForAsync(factory);
        var pubRes = await anon.GetAsync("/api/v1/clinic-closed-days");
        Assert.Equal(HttpStatusCode.OK, pubRes.StatusCode);
        using var pubDoc = JsonDocument.Parse(await pubRes.Content.ReadAsStringAsync());
        var pubDates = pubDoc.RootElement.GetProperty("data").EnumerateArray()
            .Select(x => x.GetProperty("closedDate").GetString()).ToList();
        Assert.Contains(targetDate.ToString("yyyy-MM-dd"), pubDates);
        Assert.DoesNotContain(farDate.ToString("yyyy-MM-dd"), pubDates);

        // Public locations endpoint also surfaces 14-day upcoming closed days next to openingHours
        var locRes = await anon.GetAsync("/api/v1/locations");
        Assert.Equal(HttpStatusCode.OK, locRes.StatusCode);
        using var locDoc = JsonDocument.Parse(await locRes.Content.ReadAsStringAsync());
        var firstLocClosed = locDoc.RootElement.GetProperty("data")[0].GetProperty("upcomingClosedDays")
            .EnumerateArray().Select(x => x.GetProperty("closedDate").GetString()).ToList();
        Assert.Contains(targetDate.ToString("yyyy-MM-dd"), firstLocClosed);
        Assert.DoesNotContain(farDate.ToString("yyyy-MM-dd"), firstLocClosed);
    }

    [Theory]
    [InlineData("patient@cliniccare.local")]
    [InlineData("doctor@cliniccare.local")]
    [InlineData("reception@cliniccare.local")]
    [InlineData("pharmacist@cliniccare.local")]
    [InlineData("technician@cliniccare.local")]
    [InlineData("labsupervisor@cliniccare.local")]
    public async Task AdminClosedDays_Authorization_BlocksAllNonAdminRoles(string email)
    {
        using var factory = new FixedSeedWebApplicationFactory(FixedUtc);
        using var scope = factory.Services.CreateScope();
        await DevelopmentDataSeeder.SeedMasterDataAsync(scope.ServiceProvider);

        using var client = await ClientForAsync(factory, email);
        var getRes = await client.GetAsync("/api/v1/admin/closed-days");
        var postRes = await client.PostAsJsonAsync("/api/v1/admin/closed-days", new
        {
            fromDate = FixedToday.AddDays(2).ToString("yyyy-MM-dd"),
            reason = "Thử phân quyền"
        });
        var delRes = await client.DeleteAsync("/api/v1/admin/closed-days/1");

        Assert.Equal(HttpStatusCode.Forbidden, getRes.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, postRes.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, delRes.StatusCode);
    }

    [Fact]
    public async Task AdminClosedDays_AnonymousReturns401_WhilePublicReturns200()
    {
        using var factory = new FixedSeedWebApplicationFactory(FixedUtc);
        using var anon = await ClientForAsync(factory);

        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync("/api/v1/admin/closed-days")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.PostAsJsonAsync("/api/v1/admin/closed-days", new
        {
            fromDate = FixedToday.AddDays(2).ToString("yyyy-MM-dd"),
            reason = "Ẩn danh"
        })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.DeleteAsync("/api/v1/admin/closed-days/1")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await anon.GetAsync("/api/v1/clinic-closed-days")).StatusCode);
    }
}
