using ClinicManagement.Application.Common.Expiry;
using ClinicManagement.Infrastructure.Expiry;
using Microsoft.Extensions.Options;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using ClinicManagement.Application.Appointments.DTOs;
using ClinicManagement.Application.Appointments.Interfaces;
using ClinicManagement.Application.AI.Interfaces;
using ClinicManagement.Application.Authentication.Interfaces;
using ClinicManagement.Application.Common.Exceptions;
using ClinicManagement.Application.Common.Models;
using ClinicManagement.Domain.Entities;
using ClinicManagement.Domain.Enums;
using ClinicManagement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using System.Data;

using ClinicManagement.Application.Common.Interfaces;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ClinicManagement.Infrastructure.Common;

namespace ClinicManagement.Infrastructure.Appointments;

public class AppointmentService : IAppointmentService
{
    private readonly ExpiryRulesOptions _expiryOptions;
    private readonly AppDbContext _dbContext;
    private readonly ICurrentUserService _currentUserService;
    private readonly IDateTimeProvider _dateTimeProvider;
    private readonly IAppointmentAvailabilityPolicy _availabilityPolicy;
    private readonly IAiBookingConfirmationStore _confirmationStore;

    public AppointmentService(
        AppDbContext dbContext,
        ICurrentUserService currentUserService,
        IDateTimeProvider dateTimeProvider,
        IAppointmentAvailabilityPolicy availabilityPolicy,
        IAiBookingConfirmationStore confirmationStore, IOptions<ExpiryRulesOptions>? expiryOptions = null)
    {
        _expiryOptions = expiryOptions?.Value ?? new ExpiryRulesOptions();
        _dbContext = dbContext;
        _currentUserService = currentUserService;
        _dateTimeProvider = dateTimeProvider;
        _availabilityPolicy = availabilityPolicy;
        _confirmationStore = confirmationStore;
    }

    public async Task<AppointmentDto> CreateAppointmentAsync(CreateAppointmentRequest request)
    {
        var currentUserId = _currentUserService.UserId;
        if (!currentUserId.HasValue)
            throw new UnauthorizedAccessException("Bạn cần đăng nhập để đặt lịch khám.");

        var normalizedReason = request.Reason?.Trim();
        if (string.IsNullOrWhiteSpace(normalizedReason) || normalizedReason.Length < 10 || normalizedReason.Length > 500)
            throw new BusinessException("VALIDATION_ERROR", "Lý do khám phải từ 10 đến 500 ký tự.");
        if (!ClinicManagement.Application.AI.DTOs.AiActionValidator.IsValidBookingReason(normalizedReason))
            throw new BusinessException("VALIDATION_ERROR", "Lý do khám không hợp lệ. Vui lòng nhập triệu chứng hoặc nhu cầu khám cụ thể.");

        // Validate the doctor account before either idempotency return path.
        var bookingDoctorUserId = await _dbContext.Doctors
            .AsNoTracking()
            .Where(d => d.Id == request.DoctorId && d.IsActive && _dbContext.Users.Any(u => u.Id == d.UserId && u.IsActive))
            .Select(d => (Guid?)d.UserId)
            .FirstOrDefaultAsync();
        if (!bookingDoctorUserId.HasValue || bookingDoctorUserId.Value == Guid.Empty)
            throw new NotFoundException("Bác sĩ không tồn tại hoặc đã ngừng hoạt động.");

        // Idempotency Key check: Return existing appointment if retry with identical payload; Conflict if payload changed
        string? idempotencyKey = request.IdempotencyKey?.Trim();
        var payloadHash = ComputePayloadHash(request);
        if (!string.IsNullOrWhiteSpace(idempotencyKey))
        {
            var existingRecord = await _dbContext.IdempotencyRecords
                .AsNoTracking()
                .FirstOrDefaultAsync(r => r.Key == idempotencyKey && r.Scope == "CreateAppointment" && r.ExpiresAtUtc > _dateTimeProvider.UtcNow);

            if (existingRecord != null)
            {
                if (existingRecord.RequestHash != payloadHash || existingRecord.UserId != currentUserId.Value)
                {
                    throw new ConflictException("IDEMPOTENCY_KEY_REUSED_WITH_DIFFERENT_PAYLOAD", "Idempotency key này đã được sử dụng cho một yêu cầu đặt lịch khác.");
                }

                if (!string.IsNullOrWhiteSpace(existingRecord.ResponseBody))
                {
                    var cachedDto = JsonSerializer.Deserialize<AppointmentDto>(existingRecord.ResponseBody, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                    if (cachedDto != null)
                    {
                        return cachedDto;
                    }
                }
            }
        }

        // 1 & 2 & 3. Validate Patient
        var patient = await _dbContext.Patients
            .FirstOrDefaultAsync(p => p.UserId == currentUserId.Value);
            
        if (patient == null)
            throw new NotFoundException("Hồ sơ bệnh nhân không tồn tại.");

        await NoShowRestrictionRule.EnsureOnlineBookingAllowedAsync(_dbContext, _dateTimeProvider, _expiryOptions, patient.Id);

        var user = await _dbContext.Users.FindAsync(currentUserId.Value);
        if (user == null || !user.IsActive)
            throw new NotFoundException("Tài khoản không tồn tại hoặc đã ngừng hoạt động.");

        if (patient.Gender == null || patient.DateOfBirth == null)
            throw new BusinessException("VALIDATION_ERROR", "Vui lòng cập nhật đầy đủ Giới tính và Ngày sinh trước khi đặt lịch.");

        // A doctor can have active assignments at several facilities. Bind the
        // appointment to a real facility now; do not infer it later from an
        // assignment that might be unrelated or changed after booking.
        var appointmentFacilityId = await ResolveAppointmentFacilityAsync(request);

        // Idempotency check: If same patient already holds this slot with an active appointment, verify payload matches
        var initialExisting = await _dbContext.Appointments
            .AsNoTracking()
            .Include(a => a.Doctor)
            .Include(a => a.Specialty)
            .Where(a => a.PatientId == patient.Id 
                     && a.AppointmentSlotId == request.AppointmentSlotId
                     && AppointmentStatusExtensions.HoldingSlotStatuses.Contains(a.Status))
            .FirstOrDefaultAsync();

        if (initialExisting != null)
        {
            if (initialExisting.DoctorId != request.DoctorId ||
                initialExisting.SpecialtyId != request.SpecialtyId ||
                initialExisting.FacilityId != appointmentFacilityId ||
                !string.Equals(initialExisting.Reason?.Trim(), normalizedReason, StringComparison.OrdinalIgnoreCase))
            {
                throw new ConflictException("IDEMPOTENCY_KEY_REUSED_WITH_DIFFERENT_PAYLOAD", "Khung giờ này đã được bạn đặt với thông tin chuyên khoa/bác sĩ/lý do khám khác.");
            }

            var initialDoctorName = "Bác sĩ";
            if (initialExisting.Doctor != null)
            {
                var docUser = await _dbContext.Users.FindAsync(initialExisting.Doctor.UserId);
                if (docUser != null) initialDoctorName = docUser.FullName;
            }

            return new AppointmentDto
            {
                Id = initialExisting.Id,
                AppointmentCode = initialExisting.DisplayCode,
                PatientId = initialExisting.PatientId,
                DoctorId = initialExisting.DoctorId,
                DoctorName = initialDoctorName,
                SpecialtyId = initialExisting.SpecialtyId,
                SpecialtyName = initialExisting.Specialty?.Name ?? "Chuyên khoa",
                FacilityId = initialExisting.FacilityId,
                AppointmentSlotId = initialExisting.AppointmentSlotId,
                AppointmentDate = initialExisting.AppointmentDate,
                StartTime = initialExisting.StartTime,
                EndTime = initialExisting.EndTime,
                Reason = initialExisting.Reason,
                Status = initialExisting.Status.ToString()
            };
        }

        // 4. Canonical Availability Policy Evaluation
        var availResult = await _availabilityPolicy.EvaluateSlotAvailabilityAsync(new SlotAvailabilityRequest
        {
            SlotId = request.AppointmentSlotId,
            DoctorId = request.DoctorId,
            SpecialtyId = request.SpecialtyId,
            PatientId = patient.Id,
            CheckAiEnabledSpecialty = false
        });

        if (!availResult.IsAvailable)
        {
            if (availResult.ReasonCode == ClinicManagement.Application.Schedules.ClinicClosedDayMessages.ErrorCode)
                throw new BusinessException(ClinicManagement.Application.Schedules.ClinicClosedDayMessages.ErrorCode, availResult.FailureReason ?? "Phòng khám nghỉ vào ngày này.");
            if (availResult.ReasonCode == "SLOT_NOT_FOUND")
                throw new NotFoundException(availResult.FailureReason ?? "Slot không tồn tại.");
            if (availResult.ReasonCode == "SLOT_ALREADY_BOOKED")
                throw new ConflictException("SLOT_ALREADY_BOOKED", availResult.FailureReason ?? "Slot đã được đặt.");
            if (availResult.ReasonCode == "PATIENT_TIME_CONFLICT")
                throw new BusinessException("PATIENT_TIME_CONFLICT", availResult.FailureReason ?? "Trùng thời gian khám.");
            if (availResult.ReasonCode == "SPECIALTY_NOT_AVAILABLE")
                throw new BusinessException("SPECIALTY_NOT_AVAILABLE", availResult.FailureReason ?? "Chuyên khoa không khả dụng.");
            if (availResult.ReasonCode == "SLOT_OUTSIDE_WORKING_HOURS")
                throw new BusinessException("SLOT_OUTSIDE_WORKING_HOURS", availResult.FailureReason ?? "Khung giờ nằm ngoài giờ làm việc.");
            if (availResult.ReasonCode == "DOCTOR_NOT_AVAILABLE" || availResult.ReasonCode == "SUNDAY_CLOSED" 
                || availResult.ReasonCode == "DOCTOR_NOT_SCHEDULED" || availResult.ReasonCode == "DOCTOR_ON_LEAVE")
                throw new BusinessException("DOCTOR_NOT_AVAILABLE", availResult.FailureReason ?? "Bác sĩ không khả dụng.");

            throw new BusinessException("VALIDATION_ERROR", availResult.FailureReason ?? "Thông tin đặt lịch không hợp lệ.");
        }

        var doctorName = availResult.DoctorName ?? "Bác sĩ";
        var specialtyName = availResult.SpecialtyName ?? "Chuyên khoa";

        // TRANSACTION: Serializable to prevent overlapping inserts
        IDbContextTransaction? transaction = null;
        try
        {
            transaction = await _dbContext.Database.BeginTransactionAsync(IsolationLevel.Serializable);

            AiBookingConfirmationValidationResult? confirmationValidation = null;
            if (!string.IsNullOrWhiteSpace(request.ConfirmationId))
            {
                if (string.IsNullOrWhiteSpace(request.ContextSnapshotId) ||
                    string.IsNullOrWhiteSpace(request.SessionId) ||
                    string.IsNullOrWhiteSpace(request.DraftId) ||
                    !request.DraftVersion.HasValue)
                {
                    await transaction.RollbackAsync();
                    throw new BusinessException("MISSING_CONFIRMATION_CONTEXT", "Thiếu thông tin phiên xác nhận AI. Vui lòng mở lại bản nháp và xác nhận lại.");
                }

                var confirmationSlot = await _dbContext.AppointmentSlots
                    .AsNoTracking()
                    .FirstOrDefaultAsync(s => s.Id == request.AppointmentSlotId);
                if (confirmationSlot == null)
                {
                    await transaction.RollbackAsync();
                    throw new NotFoundException("Khung giờ khám không tồn tại.");
                }

                confirmationValidation = await _confirmationStore.ValidateForAppointmentAsync(new ValidateAiBookingConfirmationRequest
                {
                    ConfirmationId = request.ConfirmationId,
                    UserId = currentUserId.Value,
                    SessionId = request.SessionId,
                    DraftId = request.DraftId,
                    DraftVersion = request.DraftVersion.Value,
                    ContextSnapshotId = request.ContextSnapshotId,
                    SpecialtyId = request.SpecialtyId,
                    DoctorId = request.DoctorId,
                    SlotId = request.AppointmentSlotId,
                    FacilityId = request.FacilityId,
                    SlotDate = confirmationSlot.SlotDate,
                    StartTime = confirmationSlot.StartTime,
                    EndTime = confirmationSlot.EndTime,
                    Reason = normalizedReason!,
                    IdempotencyKey = idempotencyKey
                });
                if (!confirmationValidation.IsValid)
                {
                    await transaction.RollbackAsync();
                    throw new ConflictException(confirmationValidation.ErrorCode ?? "CONFIRMATION_INVALID", confirmationValidation.ErrorMessage ?? "Mã xác nhận AI không còn hợp lệ.");
                }

                var snapshot = await _dbContext.AiSelectionSnapshots
                    .FirstOrDefaultAsync(s => s.SnapshotId == request.ContextSnapshotId.Trim());
                var nowUtc = _dateTimeProvider.UtcNow;
                var draftCancelled = await _dbContext.AiCancelledDraftScopes.AnyAsync(c =>
                    c.UserId == currentUserId.Value &&
                    c.SessionId == request.SessionId.Trim() &&
                    c.DraftId == request.DraftId.Trim());
                if (snapshot == null || snapshot.IsRevoked || snapshot.ExpiresAtUtc <= nowUtc || draftCancelled ||
                    snapshot.UserId != currentUserId.Value ||
                    !string.Equals(snapshot.SessionId, request.SessionId.Trim(), StringComparison.Ordinal) ||
                    !string.Equals(snapshot.DraftId, request.DraftId.Trim(), StringComparison.Ordinal) ||
                    snapshot.DraftVersion != request.DraftVersion)
                {
                    await transaction.RollbackAsync();
                    throw new ConflictException("CONFIRMATION_CONTEXT_INVALID", "Bản nháp hoặc lựa chọn AI đã bị thay đổi, thu hồi hoặc hủy.");
                }
            }

            if (!string.IsNullOrWhiteSpace(idempotencyKey))
            {
                var txExistingRecord = await _dbContext.IdempotencyRecords
                    .FirstOrDefaultAsync(r => r.Key == idempotencyKey && r.Scope == "CreateAppointment" && r.ExpiresAtUtc > _dateTimeProvider.UtcNow);
                if (txExistingRecord != null)
                {
                    await transaction.RollbackAsync();
                    if (txExistingRecord.RequestHash != payloadHash || txExistingRecord.UserId != currentUserId.Value)
                    {
                        throw new ConflictException("IDEMPOTENCY_KEY_REUSED_WITH_DIFFERENT_PAYLOAD", "Idempotency key này đã được sử dụng cho một yêu cầu đặt lịch khác.");
                    }
                    if (!string.IsNullOrWhiteSpace(txExistingRecord.ResponseBody))
                    {
                        var cachedDto = JsonSerializer.Deserialize<AppointmentDto>(txExistingRecord.ResponseBody, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                        if (cachedDto != null)
                        {
                            return cachedDto;
                        }
                    }
                }
            }

            // Idempotency check: If same patient already has an active appointment for this slot, return it
            var existingAppointment = await _dbContext.Appointments
                .Where(a => a.PatientId == patient.Id 
                         && a.AppointmentSlotId == request.AppointmentSlotId
                         && AppointmentStatusExtensions.HoldingSlotStatuses.Contains(a.Status))
                .FirstOrDefaultAsync();

            if (existingAppointment != null)
            {
                await transaction.RollbackAsync();
                if (existingAppointment.DoctorId != request.DoctorId ||
                    existingAppointment.SpecialtyId != request.SpecialtyId ||
                    existingAppointment.FacilityId != appointmentFacilityId ||
                    !string.Equals(existingAppointment.Reason?.Trim(), normalizedReason, StringComparison.OrdinalIgnoreCase))
                {
                    throw new ConflictException("IDEMPOTENCY_KEY_REUSED_WITH_DIFFERENT_PAYLOAD", "Khung giờ này đã được bạn đặt với thông tin chuyên khoa/bác sĩ/lý do khám khác.");
                }
                return new AppointmentDto
                {
                    Id = existingAppointment.Id,
                    AppointmentCode = existingAppointment.DisplayCode,
                    PatientId = existingAppointment.PatientId,
                    DoctorId = existingAppointment.DoctorId,
                    DoctorName = doctorName,
                    SpecialtyId = existingAppointment.SpecialtyId,
                    SpecialtyName = specialtyName,
                    FacilityId = existingAppointment.FacilityId,
                    AppointmentSlotId = existingAppointment.AppointmentSlotId,
                    AppointmentDate = existingAppointment.AppointmentDate,
                    StartTime = existingAppointment.StartTime,
                    EndTime = existingAppointment.EndTime,
                    Reason = existingAppointment.Reason,
                    Status = existingAppointment.Status.ToString()
                };
            }

            // 11. Lock and update slot atomically
            var affectedRows = await _dbContext.AppointmentSlots
                .Where(s => s.Id == request.AppointmentSlotId && !s.IsBooked)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.IsBooked, true));

            if (affectedRows == 0)
            {
                // Rollback current transaction first to break snapshot isolation
                await transaction.RollbackAsync();

                // Check if the slot was booked by the SAME patient in another concurrent request
                var samePatientAppointment = await _dbContext.Appointments
                    .AsNoTracking()
                    .Where(a => a.PatientId == patient.Id 
                             && a.AppointmentSlotId == request.AppointmentSlotId
                             && AppointmentStatusExtensions.HoldingSlotStatuses.Contains(a.Status))
                    .FirstOrDefaultAsync();

                if (samePatientAppointment != null)
                {
                    if (samePatientAppointment.DoctorId != request.DoctorId ||
                        samePatientAppointment.SpecialtyId != request.SpecialtyId ||
                        samePatientAppointment.FacilityId != appointmentFacilityId ||
                        !string.Equals(samePatientAppointment.Reason?.Trim(), normalizedReason, StringComparison.OrdinalIgnoreCase))
                    {
                        throw new ConflictException("IDEMPOTENCY_KEY_REUSED_WITH_DIFFERENT_PAYLOAD", "Khung giờ này đã được bạn đặt với thông tin chuyên khoa/bác sĩ/lý do khám khác.");
                    }
                    return new AppointmentDto
                    {
                        Id = samePatientAppointment.Id,
                        AppointmentCode = samePatientAppointment.DisplayCode,
                        PatientId = samePatientAppointment.PatientId,
                        DoctorId = samePatientAppointment.DoctorId,
                        DoctorName = doctorName,
                        SpecialtyId = samePatientAppointment.SpecialtyId,
                        SpecialtyName = specialtyName,
                        FacilityId = samePatientAppointment.FacilityId,
                        AppointmentSlotId = samePatientAppointment.AppointmentSlotId,
                        AppointmentDate = samePatientAppointment.AppointmentDate,
                        StartTime = samePatientAppointment.StartTime,
                        EndTime = samePatientAppointment.EndTime,
                        Reason = samePatientAppointment.Reason,
                        Status = samePatientAppointment.Status.ToString()
                    };
                }

                throw new ConflictException("SLOT_ALREADY_BOOKED", "Slot đã được đặt hoặc không khả dụng.");
            }

            // 12. Check overlap for Patient using the canonical slot-holding policy
            var slot = await _dbContext.AppointmentSlots.FindAsync(request.AppointmentSlotId)
                ?? throw new NotFoundException("Slot không tồn tại.");
            var overlappingAppointment = await _dbContext.Appointments
                .Where(a => a.PatientId == patient.Id 
                         && a.AppointmentDate == slot.SlotDate
                         && AppointmentStatusExtensions.HoldingSlotStatuses.Contains(a.Status)
                         && a.StartTime < slot.EndTime 
                         && a.EndTime > slot.StartTime)
                .FirstOrDefaultAsync();

            if (overlappingAppointment != null)
                throw new BusinessException("PATIENT_TIME_CONFLICT", "Bạn đã có lịch khám khác trùng hoặc giao lấp thời gian với slot này.");

            // Create Appointment
            var appointmentCode = ClinicManagement.Infrastructure.Common.BusinessDisplay.RandomCode("APT", _dateTimeProvider.VietnamToday, 8);

            var appointment = new Appointment
            {
                AppointmentCode = appointmentCode,
                PatientId = patient.Id,
                DoctorId = request.DoctorId,
                SpecialtyId = request.SpecialtyId,
                FacilityId = appointmentFacilityId,
                AppointmentSlotId = slot.Id,
                AppointmentDate = slot.SlotDate,
                StartTime = slot.StartTime,
                EndTime = slot.EndTime,
                Reason = normalizedReason,
                Status = AppointmentStatus.Pending
            };

            _dbContext.Appointments.Add(appointment);
            await _dbContext.SaveChangesAsync(); // Save to generate ID

            // Create History
            var history = new AppointmentHistory
            {
                AppointmentId = appointment.Id,
                Action = AppointmentHistoryAction.Created,
                OldStatus = null,
                NewStatus = AppointmentStatus.Pending,
                PerformedByUserId = currentUserId.Value,
                CreatedAt = DateTime.UtcNow
            };

            _dbContext.AppointmentHistories.Add(history);
            UserActionAudit.Appointment(_dbContext, currentUserId.Value, UserActionAudit.CreateAppointment, appointment, "Đặt lịch hẹn", _dateTimeProvider.UtcNow);

            // Create in-app notification for patient
            _dbContext.Notifications.Add(new Notification
            {
                UserId = currentUserId.Value,
                Type = NotificationType.Appointment,
                Title = "Đặt lịch khám thành công",
                Message = $"Lịch khám #{appointment.DisplayCode} ngày {appointment.AppointmentDate:dd/MM/yyyy} lúc {appointment.StartTime:HH\\:mm} đã được gửi, đang chờ phòng khám xác nhận.",
                Route = "/patient/appointments",
                RelatedEntityType = "Appointment",
                RelatedEntityId = appointment.Id.ToString(),
                DedupeKey = $"appt_booked_pat_{appointment.Id}",
                IsRead = false,
                CreatedAtUtc = DateTime.UtcNow
            });

            // Notify active receptionists
            var recRole = await _dbContext.Roles.FirstOrDefaultAsync(r => r.Name == ClinicManagement.Application.Common.Constants.RoleNames.Receptionist);
            if (recRole != null)
            {
                var activeRecUserIds = await (from userRole in _dbContext.UserRoles
                                               join staff in _dbContext.StaffFacilityAssignments on userRole.UserId equals staff.UserId
                                               join recipient in _dbContext.Users on userRole.UserId equals recipient.Id
                                               where userRole.RoleId == recRole.Id && recipient.IsActive && staff.IsActive &&
                                                     staff.Role == ClinicManagement.Application.Common.Constants.RoleNames.Receptionist &&
                                                     staff.FacilityId == appointmentFacilityId
                                               select recipient.Id)
                    .Distinct()
                    .ToListAsync();

                foreach (var recUserId in activeRecUserIds)
                {
                    _dbContext.Notifications.Add(new Notification
                    {
                        UserId = recUserId,
                        Type = NotificationType.Appointment,
                        Title = "Lịch khám mới chờ xử lý",
                        Message = $"Bệnh nhân đã đặt lịch khám #{appointment.DisplayCode} ngày {appointment.AppointmentDate:dd/MM/yyyy}.",
                        Route = "/reception/appointments",
                        RelatedEntityType = "Appointment",
                        RelatedEntityId = appointment.Id.ToString(),
                        DedupeKey = $"appt_booked_rec_{appointment.Id}_{recUserId}",
                        IsRead = false,
                        CreatedAtUtc = DateTime.UtcNow
                    });
                }
            }

            var resultDto = new AppointmentDto
            {
                Id = appointment.Id,
                AppointmentCode = appointment.DisplayCode,
                PatientId = appointment.PatientId,
                DoctorId = appointment.DoctorId,
                DoctorName = doctorName,
                SpecialtyId = appointment.SpecialtyId,
                SpecialtyName = specialtyName,
                FacilityId = appointment.FacilityId,
                AppointmentSlotId = appointment.AppointmentSlotId,
                AppointmentDate = appointment.AppointmentDate,
                StartTime = appointment.StartTime,
                EndTime = appointment.EndTime,
                Reason = appointment.Reason,
                Status = appointment.Status.ToString()
            };

            if (!string.IsNullOrWhiteSpace(idempotencyKey))
            {
                var idemRecord = new IdempotencyRecord
                {
                    Key = idempotencyKey,
                    Scope = "CreateAppointment",
                    UserId = currentUserId.Value,
                    RequestHash = payloadHash,
                    StatusCode = 201,
                    ResponseBody = JsonSerializer.Serialize(resultDto),
                    CreatedAtUtc = _dateTimeProvider.UtcNow,
                    ExpiresAtUtc = _dateTimeProvider.UtcNow.AddHours(24)
                };
                _dbContext.IdempotencyRecords.Add(idemRecord);
            }

            if (confirmationValidation?.IsValid == true && !string.IsNullOrWhiteSpace(request.ConfirmationId))
            {
                await _confirmationStore.MarkUsedAsync(request.ConfirmationId, appointment.Id, idempotencyKey);
            }

            await _dbContext.SaveChangesAsync();

            await transaction.CommitAsync();

            return resultDto;
        }
        catch (Exception ex) when (IsConcurrencyOrConflictException(ex))
        {
            if (transaction != null)
            {
                try { await transaction.RollbackAsync(); } catch { }
            }

            _dbContext.ChangeTracker.Clear();

            // A concurrency fallback is only a retry success when every
            // booking identity and the AI confirmation/idempotency contract
            // matches the request. A same-slot appointment alone is not proof
            // that this request created or owns it.
            var samePatientAppointment = await _dbContext.Appointments
                .AsNoTracking()
                .Where(a => a.PatientId == patient.Id 
                         && a.AppointmentSlotId == request.AppointmentSlotId
                         && AppointmentStatusExtensions.HoldingSlotStatuses.Contains(a.Status))
                .FirstOrDefaultAsync();

            if (samePatientAppointment != null &&
                samePatientAppointment.PatientId == patient.Id &&
                samePatientAppointment.DoctorId == request.DoctorId &&
                samePatientAppointment.SpecialtyId == request.SpecialtyId &&
                samePatientAppointment.FacilityId == appointmentFacilityId &&
                samePatientAppointment.AppointmentSlotId == request.AppointmentSlotId &&
                string.Equals(samePatientAppointment.Reason?.Trim(), normalizedReason, StringComparison.OrdinalIgnoreCase))
            {
                var idempotencyMatches = false;
                if (!string.IsNullOrWhiteSpace(idempotencyKey))
                {
                    var record = await _dbContext.IdempotencyRecords
                        .AsNoTracking()
                        .FirstOrDefaultAsync(r => r.Key == idempotencyKey && r.Scope == "CreateAppointment", CancellationToken.None);
                    idempotencyMatches = record != null &&
                        record.UserId == currentUserId.Value &&
                        record.RequestHash == payloadHash;
                }

                var confirmationMatches = string.IsNullOrWhiteSpace(request.ConfirmationId);
                if (!string.IsNullOrWhiteSpace(request.ConfirmationId))
                {
                    var confirmation = await _dbContext.AiBookingConfirmations
                        .AsNoTracking()
                        .FirstOrDefaultAsync(c => c.ConfirmationId == request.ConfirmationId.Trim(), CancellationToken.None);
                    confirmationMatches = confirmation != null &&
                        confirmation.UserId == currentUserId.Value &&
                        confirmation.UsedAppointmentId == samePatientAppointment.Id &&
                        string.Equals(confirmation.UsedIdempotencyKey, idempotencyKey?.Trim(), StringComparison.Ordinal);
                }

                if (!idempotencyMatches || !confirmationMatches)
                {
                    throw new ConflictException("CONCURRENCY_FALLBACK_CONTRACT_MISMATCH", "Giao dịch đặt lịch đồng thời không khớp với yêu cầu hiện tại.");
                }

                return new AppointmentDto
                {
                    Id = samePatientAppointment.Id,
                    AppointmentCode = samePatientAppointment.DisplayCode,
                    PatientId = samePatientAppointment.PatientId,
                    DoctorId = samePatientAppointment.DoctorId,
                    DoctorName = doctorName,
                    SpecialtyId = samePatientAppointment.SpecialtyId,
                    SpecialtyName = specialtyName,
                    FacilityId = samePatientAppointment.FacilityId,
                    AppointmentSlotId = samePatientAppointment.AppointmentSlotId,
                    AppointmentDate = samePatientAppointment.AppointmentDate,
                    StartTime = samePatientAppointment.StartTime,
                    EndTime = samePatientAppointment.EndTime,
                    Reason = samePatientAppointment.Reason,
                    Status = samePatientAppointment.Status.ToString()
                };
            }

            throw new ConflictException("SLOT_ALREADY_BOOKED", "Slot đã được đặt hoặc đang có giao dịch xử lý đồng thời.");
        }
        catch
        {
            if (transaction != null)
            {
                try { await transaction.RollbackAsync(); } catch { }
            }
            throw;
        }
        finally
        {
            if (transaction != null)
            {
                await transaction.DisposeAsync();
            }
        }
    }

    public async Task<PagedResult<AppointmentDto>> GetPatientAppointmentsAsync(string? status, int page, int pageSize)
    {
        page = page < 1 ? 1 : page;
        pageSize = pageSize < 1 ? 10 : Math.Min(pageSize, 100);

        var currentUserId = _currentUserService.UserId;
        if (currentUserId == null || currentUserId == Guid.Empty)
            throw new UnauthorizedException("Chưa đăng nhập.");

        var patient = await _dbContext.Patients.FirstOrDefaultAsync(p => p.UserId == currentUserId.Value);
        if (patient == null)
            throw new NotFoundException("Hồ sơ bệnh nhân không tồn tại.");

        var query = _dbContext.Appointments
            .AsNoTracking()
            .Where(a => a.PatientId == patient.Id);

        if (!string.IsNullOrEmpty(status) && Enum.TryParse<AppointmentStatus>(status, true, out var parsedStatus))
        {
            query = query.Where(a => a.Status == parsedStatus);
        }

        query = query.OrderByDescending(a => a.AppointmentDate).ThenByDescending(a => a.StartTime);

        var totalItems = await query.CountAsync();
        var items = await (from a in query
                           join d in _dbContext.Doctors on a.DoctorId equals d.Id
                           join u in _dbContext.Users on d.UserId equals u.Id
                           join s in _dbContext.Specialties on a.SpecialtyId equals s.Id
                           select new AppointmentDto
                           {
                               Id = a.Id,
                               AppointmentCode = (a.ShortCode ?? a.AppointmentCode),
                               PatientId = a.PatientId,
                               DoctorId = a.DoctorId,
                               DoctorName = u.FullName,
                               SpecialtyId = a.SpecialtyId,
                               SpecialtyName = s.Name,
                               FacilityId = a.FacilityId,
                               AppointmentSlotId = a.AppointmentSlotId,
                               AppointmentDate = a.AppointmentDate,
                               StartTime = a.StartTime,
                               EndTime = a.EndTime,
                               Reason = a.Reason,
                               Status = a.Status.ToString()
                           })
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        return new PagedResult<AppointmentDto>(items, totalItems, page, pageSize);
    }

    public async Task<AppointmentDto> GetPatientAppointmentByIdAsync(long appointmentId)
    {
        var currentUserId = _currentUserService.UserId;
        if (currentUserId == null || currentUserId == Guid.Empty)
            throw new UnauthorizedException("Chưa đăng nhập.");

        var patient = await _dbContext.Patients.FirstOrDefaultAsync(p => p.UserId == currentUserId.Value);
        if (patient == null)
            throw new NotFoundException("Hồ sơ bệnh nhân không tồn tại.");

        var appointment = await (from a in _dbContext.Appointments.AsNoTracking()
                                 join d in _dbContext.Doctors on a.DoctorId equals d.Id
                                 join u in _dbContext.Users on d.UserId equals u.Id
                                 join s in _dbContext.Specialties on a.SpecialtyId equals s.Id
                                 where a.Id == appointmentId && a.PatientId == patient.Id
                                 select new AppointmentDto
                                 {
                                     Id = a.Id,
                                     AppointmentCode = (a.ShortCode ?? a.AppointmentCode),
                                     PatientId = a.PatientId,
                                     DoctorId = a.DoctorId,
                                     DoctorName = u.FullName,
                                     SpecialtyId = a.SpecialtyId,
                                     SpecialtyName = s.Name,
                                     FacilityId = a.FacilityId,
                                     AppointmentSlotId = a.AppointmentSlotId,
                                     AppointmentDate = a.AppointmentDate,
                                     StartTime = a.StartTime,
                                     EndTime = a.EndTime,
                                     Reason = a.Reason,
                                     Status = a.Status.ToString()
                                 }).FirstOrDefaultAsync();

        if (appointment == null)
            throw new NotFoundException("Lịch hẹn không tồn tại hoặc bạn không có quyền xem.");

        return appointment;
    }

    public async Task<List<AppointmentHistoryDto>> GetAppointmentHistoryAsync(long appointmentId)
    {
        var currentUserId = _currentUserService.UserId;
        if (currentUserId == null || currentUserId == Guid.Empty)
            throw new UnauthorizedException("Chưa đăng nhập.");

        var patient = await _dbContext.Patients.FirstOrDefaultAsync(p => p.UserId == currentUserId.Value);
        if (patient == null)
            throw new NotFoundException("Hồ sơ bệnh nhân không tồn tại.");

        var appointmentExists = await _dbContext.Appointments
            .AnyAsync(a => a.Id == appointmentId && a.PatientId == patient.Id);

        if (!appointmentExists)
            throw new NotFoundException("Lịch hẹn không tồn tại hoặc bạn không có quyền xem.");

        return await _dbContext.AppointmentHistories
            .AsNoTracking()
            .Where(h => h.AppointmentId == appointmentId)
            .OrderByDescending(h => h.CreatedAt)
            .Select(h => new AppointmentHistoryDto
            {
                Id = h.Id,
                AppointmentId = h.AppointmentId,
                Action = h.Action.ToString(),
                OldStatus = h.OldStatus.HasValue ? h.OldStatus.Value.ToString() : null,
                NewStatus = h.NewStatus.HasValue ? h.NewStatus.Value.ToString() : null,
                Note = h.Note,
                PerformedByUserId = h.PerformedByUserId,
                CreatedAt = h.CreatedAt
            })
            .ToListAsync();
    }

    public async Task<List<AppointmentLookupDto>> LookupAppointmentsAsync(string query, string? phone = null)
    {
        var cleanPhone = NormalizeLookupPhone(phone);
        if (string.IsNullOrWhiteSpace(query) || DisplayCodeSearch.Compact(query).Length < 3 || string.IsNullOrEmpty(cleanPhone))
            return new List<AppointmentLookupDto>();

        var cleanQuery = DisplayCodeSearch.Canonical(query);

        var queryable = from a in _dbContext.Appointments
                        join p in _dbContext.Patients on a.PatientId equals p.Id
                        join pu in _dbContext.Users on p.UserId equals (Guid?)pu.Id into patientUsers
                        from pu in patientUsers.DefaultIfEmpty()
                        join s in _dbContext.Specialties on a.SpecialtyId equals s.Id
                        join d in _dbContext.Doctors on a.DoctorId equals d.Id
                        join du in _dbContext.Users on d.UserId equals du.Id
                        where a.ShortCode == cleanQuery || a.AppointmentCode.ToUpper() == cleanQuery
                        orderby a.AppointmentDate descending, a.StartTime descending
                        select new
                        {
                            AppointmentCode = a.ShortCode ?? a.AppointmentCode,
                            a.AppointmentDate,
                            a.StartTime,
                            a.EndTime,
                            SpecialtyName = s.Name,
                            DoctorName = (string.IsNullOrWhiteSpace(d.AcademicTitle) ? "" : d.AcademicTitle + ". ") + du.FullName,
                            Status = a.Status.ToString(),
                            PatientName = p.FullName,
                            AccountName = pu != null ? pu.FullName : null,
                            PatientPhone = p.PhoneNumber,
                            AccountPhone = pu != null ? pu.PhoneNumber : null
                        };

        var rows = await queryable.Take(10).ToListAsync();
        // Hồ sơ bệnh nhân là nguồn chính vì bệnh nhân đăng ký tại quầy không có tài khoản.
        var items = rows.Select(x => new
        {
            x.AppointmentCode, x.AppointmentDate, x.StartTime, x.EndTime, x.SpecialtyName, x.DoctorName, x.Status,
            FullName = string.IsNullOrWhiteSpace(x.PatientName) ? x.AccountName : x.PatientName,
            PhoneNumber = string.IsNullOrWhiteSpace(x.PatientPhone) ? x.AccountPhone : x.PatientPhone
        });

        return items.Where(x => NormalizeLookupPhone(x.PhoneNumber) == cleanPhone).Select(x => new AppointmentLookupDto
        {
            AppointmentCode = x.AppointmentCode,
            AppointmentDate = x.AppointmentDate,
            StartTime = x.StartTime.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture),
            EndTime = x.EndTime.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture),
            SpecialtyName = x.SpecialtyName,
            DoctorName = x.DoctorName,
            Status = x.Status,
            MaskedPatientName = MaskName(x.FullName),
            MaskedPhoneNumber = MaskPhone(x.PhoneNumber)
        }).ToList();
    }

    private static string NormalizeLookupPhone(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone)) return string.Empty;
        if (phone.Any(character => !char.IsAsciiDigit(character) && !char.IsWhiteSpace(character) && character is not ('+' or '-' or '(' or ')'))) return string.Empty;
        var digits = new string(phone.Where(char.IsAsciiDigit).ToArray());
        return digits.StartsWith("84", StringComparison.Ordinal) && digits.Length == 11 ? "0" + digits[2..] : digits;
    }

    private static string MaskName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "***";
        var parts = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length <= 1) return name.Length > 2 ? name[0] + "***" + name[^1] : "***";
        return parts[0] + " " + string.Join(" ", parts.Skip(1).Select(p => p[0] + "***"));
    }

    private static string MaskPhone(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone) || phone.Length < 6) return "***";
        return phone.Substring(0, 3) + "****" + phone.Substring(phone.Length - 3);
    }

    private async Task<long> ResolveAppointmentFacilityAsync(CreateAppointmentRequest request)
    {
        // A facility is eligible only when the doctor has a live Doctor
        // assignment there which can serve the requested specialty. This keeps
        // the booking binding independent of a later check-in department.
        var facilities = await AppointmentFacilityResolver.GetEligibleAsync(_dbContext, request.DoctorId, request.SpecialtyId);

        if (facilities.Count == 0)
            throw new BusinessException("FACILITY_NOT_AVAILABLE", "Không có cơ sở khả dụng cho bác sĩ và chuyên khoa đã chọn.");

        if (request.FacilityId.HasValue)
        {
            if (request.FacilityId.Value <= 0 || !facilities.Any(x => x.Id == request.FacilityId.Value))
                throw new BusinessException("FACILITY_SCOPE_DENIED", "Cơ sở được chọn không có bác sĩ/chuyên khoa khả dụng cho lịch hẹn này.");
            return request.FacilityId.Value;
        }

        var defaultFacility = AppointmentFacilityResolver.DefaultFor(facilities);
        if (defaultFacility != null)
            return defaultFacility.Id;

        throw new BusinessException(
            "FACILITY_SELECTION_REQUIRED",
            "Bác sĩ có nhiều cơ sở phù hợp; vui lòng chọn cơ sở trước khi đặt lịch.");
    }

    private static bool IsConcurrencyOrConflictException(Exception ex)
    {
        if (ex is ConflictException || ex is BusinessException || ex is NotFoundException)
            return false;

        var curr = ex;
        while (curr != null)
        {
            if (curr is DbUpdateConcurrencyException)
                return true;

            if (curr is Microsoft.Data.SqlClient.SqlException sql && sql.Number is 1205 or 1222 or 3960 or 3961)
                return true;
            if (curr is Microsoft.Data.Sqlite.SqliteException sqlite && sqlite.SqliteErrorCode is 5 or 6)
                return true;

            // EF entries identify the affected aggregate; unrelated unique failures
            // (for example notification/idempotency rows) are not slot conflicts.
            if (curr is DbUpdateException update && update.Entries.Count > 0 && update.Entries.All(e => e.Entity is Appointment or AppointmentSlot))
            {
                for (var cause = update.InnerException; cause != null; cause = cause.InnerException)
                {
                    if (cause is Microsoft.Data.SqlClient.SqlException uniqueSql && uniqueSql.Number is 2601 or 2627)
                        return true;
                    if (cause is Microsoft.Data.Sqlite.SqliteException uniqueSqlite &&
                        uniqueSqlite.SqliteErrorCode == 19 && uniqueSqlite.SqliteExtendedErrorCode is 1555 or 2067)
                        return true;
                }
            }

            curr = curr.InnerException;
        }

        return false;
    }

    private static string ComputePayloadHash(CreateAppointmentRequest request)
    {
        var normalized = new
        {
            request.DoctorId,
            request.SpecialtyId,
            request.FacilityId,
            request.AppointmentSlotId,
            Reason = request.Reason?.Trim(),
            request.ConfirmationId,
            request.ContextSnapshotId,
            request.SessionId,
            request.DraftId,
            request.DraftVersion
        };
        var json = System.Text.Json.JsonSerializer.Serialize(normalized);
        using var sha = System.Security.Cryptography.SHA256.Create();
        var bytes = sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(json));
        return Convert.ToHexString(bytes);
    }
}
