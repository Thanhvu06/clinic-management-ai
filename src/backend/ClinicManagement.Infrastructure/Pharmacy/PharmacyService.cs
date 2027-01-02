using ClinicManagement.Application.Common.Expiry;
using ClinicManagement.Infrastructure.Expiry;
using Microsoft.Extensions.Options;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Text.Json;
using ClinicManagement.Application.Authentication.Interfaces;
using ClinicManagement.Application.Common.Exceptions;
using ClinicManagement.Application.Common.Interfaces;
using ClinicManagement.Application.Common.Models;
using ClinicManagement.Application.Pharmacy.DTOs;
using ClinicManagement.Application.Pharmacy.Interfaces;
using ClinicManagement.Application.Prescriptions.DTOs;
using ClinicManagement.Domain.Entities;
using ClinicManagement.Domain.Enums;
using ClinicManagement.Infrastructure.Common;
using ClinicManagement.Infrastructure.Persistence;
using ClinicManagement.Infrastructure.Visits;
using Microsoft.EntityFrameworkCore;
using Microsoft.Data.SqlClient;
using Microsoft.Data.Sqlite;

namespace ClinicManagement.Infrastructure.Pharmacy;

public class PharmacyService : IPharmacyService
{
    private readonly ExpiryRulesOptions _expiryOptions;
    private readonly AppDbContext _dbContext;
    private readonly ICurrentUserService _currentUserService;
    private readonly IPrescriptionPaymentEligibilityService _paymentEligibility;
    private readonly IFacilityAuthorizationService _facilityAuthService;
    private readonly IDateTimeProvider _dateTimeProvider;
    private readonly MedicineBatchAllocator _batchAllocator;

    public PharmacyService(
        AppDbContext dbContext,
        ICurrentUserService currentUserService,
        IPrescriptionPaymentEligibilityService paymentEligibility,
        IFacilityAuthorizationService facilityAuthService,
        IDateTimeProvider dateTimeProvider, IOptions<ExpiryRulesOptions>? expiryOptions = null)
    {
        _expiryOptions = expiryOptions?.Value ?? new ExpiryRulesOptions();
        _dbContext = dbContext;
        _currentUserService = currentUserService;
        _paymentEligibility = paymentEligibility;
        _facilityAuthService = facilityAuthService;
        _dateTimeProvider = dateTimeProvider;
        _batchAllocator = new MedicineBatchAllocator(dbContext, dateTimeProvider);
    }

    public Task<PrescriptionPaymentEligibilityDto> EvaluatePrescriptionPaymentAsync(long prescriptionId, CancellationToken cancellationToken = default) =>
        _paymentEligibility.EvaluateAsync(prescriptionId, cancellationToken);

    public async Task<PharmacyDashboardDto> GetDashboardStatsAsync()
    {
        var vietnamDate = _dateTimeProvider.VietnamToday;
        var today = _dateTimeProvider.ConvertVietnamToUtc(vietnamDate.ToDateTime(TimeOnly.MinValue));
        var tomorrow = _dateTimeProvider.ConvertVietnamToUtc(vietnamDate.AddDays(1).ToDateTime(TimeOnly.MinValue));
        var pendingCount = await _dbContext.Prescriptions.CountAsync(p => p.Status == PrescriptionStatus.Issued);
        var dispensedTodayCount = await _dbContext.Prescriptions.CountAsync(p => p.Status == PrescriptionStatus.Dispensed && p.DispensedAt >= today && p.DispensedAt < tomorrow);
        var lowStockCount = await _dbContext.Medicines.WithUsableStock(_dbContext, vietnamDate)
            .CountAsync(stock => stock.Medicine.IsActive && stock.Quantity <= stock.Medicine.ReorderLevel);
        var totalActiveMedicines = await _dbContext.Medicines.CountAsync(m => m.IsActive);

        return new PharmacyDashboardDto
        {
            PendingPrescriptionsCount = pendingCount,
            DispensedTodayCount = dispensedTodayCount,
            LowStockCount = lowStockCount,
            TotalActiveMedicines = totalActiveMedicines
        };
    }

    public async Task<PagedResult<PharmacyPrescriptionListDto>> GetPrescriptionsAsync(string? status, string? search, int page, int pageSize)
    {
        page = Math.Max(1, page);
        pageSize = pageSize < 1 ? 10 : Math.Min(pageSize, 100);
        var query = from p in _dbContext.Prescriptions.AsNoTracking()
                    join a in _dbContext.Appointments.AsNoTracking() on p.AppointmentId equals a.Id into apts
                    from a in apts.DefaultIfEmpty()
                    join v in _dbContext.PatientVisits.AsNoTracking() on p.PatientVisitId equals v.Id into visits
                    from v in visits.DefaultIfEmpty()
                    join pt in _dbContext.Patients.AsNoTracking() on p.PatientId equals pt.Id
                    join ptu in _dbContext.Users.AsNoTracking() on pt.UserId equals ptu.Id into pusers
                    from ptu in pusers.DefaultIfEmpty()
                    join doc in _dbContext.Doctors.AsNoTracking() on p.DoctorId equals doc.Id
                    join docu in _dbContext.Users.AsNoTracking() on doc.UserId equals docu.Id into docusers
                    from docu in docusers.DefaultIfEmpty()
                    select new
                    {
                        Prescription = p,
                        Appointment = a,
                        PatientVisit = v,
                        Patient = pt,
                        PatientName = ptu != null ? ptu.FullName : (pt.FullName ?? "Bệnh nhân"),
                        PatientPhone = ptu != null ? (ptu.PhoneNumber ?? "") : (pt.PhoneNumber ?? ""),
                        DoctorName = docu != null ? docu.FullName : "Bác sĩ"
                    };

        var userId = _currentUserService.UserId ?? Guid.Empty;
        if (userId != Guid.Empty && !await _facilityAuthService.HasFullFacilityAccessAsync(userId))
        {
            var facilities = await _facilityAuthService.GetUserAccessibleFacilityIdsAsync(userId);
            query = query.Where(x => x.PatientVisit != null
                ? facilities.Contains(x.PatientVisit.FacilityId)
                : x.Appointment != null && x.Appointment.FacilityId.HasValue
                    ? facilities.Contains(x.Appointment.FacilityId.Value)
                    : true);
        }

        if (!string.IsNullOrWhiteSpace(status) && Enum.TryParse<PrescriptionStatus>(status, true, out var parsedStatus))
        {
            query = query.Where(x => x.Prescription.Status == parsedStatus);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim().ToLower();
            var searchClean = s.StartsWith("#") ? s.Substring(1) : s;
            var code = DisplayCodeSearch.Canonical(s);
            var prefix = DisplayCodeSearch.Compact(s);
            var isNumeric = long.TryParse(searchClean, out var searchId);
            var legacyPrescriptionId = DisplayCodeSearch.LegacyPrescriptionId(prefix);
            query = query.Where(x => x.PatientName.ToLower().Contains(s)
                                  || x.Prescription.ShortCode == code
                                  || (x.Prescription.ShortCode != null && x.Prescription.ShortCode.StartsWith(prefix))
                                  || x.Prescription.Id == legacyPrescriptionId
                                  || x.PatientPhone.Contains(s)
                                  || (x.Appointment != null && (x.Appointment.AppointmentCode.ToUpper().Contains(prefix) || x.Appointment.ShortCode == code || (x.Appointment.ShortCode != null && x.Appointment.ShortCode.StartsWith(prefix))))
                                  || (x.PatientVisit != null && (x.PatientVisit.VisitCode.ToUpper().Contains(prefix) || x.PatientVisit.ShortCode == code || (x.PatientVisit.ShortCode != null && x.PatientVisit.ShortCode.StartsWith(prefix))))
                                  || (x.Patient.MedicalRecordNumber != null && (x.Patient.MedicalRecordNumber.ToUpper().Contains(prefix) || x.Patient.ShortCode == code || (x.Patient.ShortCode != null && x.Patient.ShortCode.StartsWith(prefix))))
                                  || (isNumeric && x.Prescription.Id == searchId));
        }

        query = query.OrderByDescending(x => x.Prescription.CreatedAt);

        var totalItems = await query.CountAsync();
        var items = await query
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(x => new PharmacyPrescriptionListDto
            {
                Id = x.Prescription.Id,
                AppointmentId = x.Prescription.AppointmentId,
                PrescriptionCode = x.Prescription.ShortCode,
                AppointmentCode = x.Appointment != null ? (x.Appointment.ShortCode ?? x.Appointment.AppointmentCode) : (x.PatientVisit != null ? (x.PatientVisit.ShortCode ?? x.PatientVisit.VisitCode) : string.Empty),
                AppointmentDate = x.Appointment != null ? x.Appointment.AppointmentDate : (x.PatientVisit != null ? x.PatientVisit.VisitDate : DateOnly.FromDateTime(x.Prescription.CreatedAt)),
                PatientVisitId = x.Prescription.PatientVisitId,
                VisitCode = x.PatientVisit != null ? (x.PatientVisit.ShortCode ?? x.PatientVisit.VisitCode) : null,
                PatientName = x.PatientName,
                PatientPhone = x.PatientPhone,
                DoctorName = x.DoctorName,
                Status = x.Prescription.Status.ToString(),
                ItemCount = x.Prescription.Items.Count,
                CreatedAt = x.Prescription.CreatedAt,
                DispensedAt = x.Prescription.DispensedAt,
                Notes = x.Prescription.Notes
            })
            .ToListAsync();

        return new PagedResult<PharmacyPrescriptionListDto>(items, totalItems, page, pageSize);
    }

    public async Task<PrescriptionDetailDto> GetPrescriptionByIdAsync(long id)
    {
        await ValidatePrescriptionAccessAsync(id);
        var prescription = await _dbContext.Prescriptions
            .AsNoTracking()
            .Include(p => p.Items)
                .ThenInclude(i => i.Medicine)
            .Include(p => p.Appointment)
            .Include(p => p.PatientVisit)
            .Include(p => p.Patient)
            .Include(p => p.Doctor)
            .FirstOrDefaultAsync(p => p.Id == id);

        if (prescription == null) throw new NotFoundException("Đơn thuốc không tồn tại.");

        var patientUser = prescription.Patient != null && prescription.Patient.UserId.HasValue
            ? await _dbContext.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == prescription.Patient.UserId.Value) 
            : null;
        var doctorUser = prescription.Doctor != null 
            ? await _dbContext.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == prescription.Doctor.UserId) 
            : null;

        var medicineIds = prescription.Items.Select(item => item.MedicineId).ToList();
        var usableStocks = await _dbContext.Medicines.AsNoTracking().Where(medicine => medicineIds.Contains(medicine.Id))
            .WithUsableStock(_dbContext, _dateTimeProvider.VietnamToday)
            .ToDictionaryAsync(stock => stock.Medicine.Id, stock => stock.Quantity);
        var batchAllocations = await _dbContext.MedicineStockTransactions.AsNoTracking()
            .Where(transaction => transaction.PrescriptionId == prescription.Id && transaction.MedicineBatchId != null &&
                (transaction.Type == MedicineStockTransactionType.Reservation || transaction.Type == MedicineStockTransactionType.ReservationCancelled ||
                 transaction.Type == MedicineStockTransactionType.Dispense))
            .GroupBy(transaction => new { transaction.MedicineId, transaction.MedicineBatchId, transaction.MedicineBatch!.BatchNumber, transaction.MedicineBatch.ExpiryDate })
            .Select(group => new { group.Key.MedicineId, group.Key.MedicineBatchId, group.Key.BatchNumber, group.Key.ExpiryDate, Quantity = -group.Sum(transaction => transaction.QuantityChange) })
            .Where(allocation => allocation.Quantity > 0)
            .OrderBy(allocation => allocation.ExpiryDate).ThenBy(allocation => allocation.MedicineBatchId).ToListAsync();

        return new PrescriptionDetailDto
        {
            Id = prescription.Id,
            AppointmentId = prescription.AppointmentId,
            PrescriptionCode = BusinessDisplay.PrescriptionCode(prescription, _dateTimeProvider),
            AppointmentCode = prescription.Appointment?.DisplayCode ?? (prescription.PatientVisit != null ? prescription.PatientVisit.DisplayCode : (prescription.AppointmentId.HasValue ? $"APT-{prescription.AppointmentId}" : string.Empty)),
            PatientVisitId = prescription.PatientVisitId,
            VisitCode = prescription.PatientVisit?.DisplayCode,
            PatientId = prescription.PatientId,
            PatientName = patientUser?.FullName ?? prescription.Patient?.FullName ?? "Bệnh nhân",
            PatientPhone = patientUser?.PhoneNumber ?? prescription.Patient?.PhoneNumber ?? "",
            DoctorId = prescription.DoctorId,
            DoctorName = doctorUser?.FullName ?? "Bác sĩ",
            Status = prescription.Status.ToString(),
            Notes = prescription.Notes,
            CreatedAt = prescription.CreatedAt,
            DispensedAt = prescription.DispensedAt,
            SafetyWarnings = string.IsNullOrWhiteSpace(prescription.SafetyWarningsSnapshot) ? new() :
                JsonSerializer.Deserialize<List<PrescriptionSafetyWarningDto>>(prescription.SafetyWarningsSnapshot, new JsonSerializerOptions(JsonSerializerDefaults.Web)) ?? new(),
            SafetyOverrideReason = prescription.SafetyOverrideReason,
            Items = prescription.Items.Select(i => new PrescriptionDetailItemDto
            {
                MedicineId = i.MedicineId,
                MedicineCode = i.Medicine?.Code ?? "",
                MedicineName = i.Medicine?.Name ?? "Thuốc",
                Unit = i.Medicine?.Unit ?? "Hộp",
                Quantity = i.Quantity,
                AvailableStock = usableStocks.GetValueOrDefault(i.MedicineId),
                BatchAllocations = batchAllocations.Where(allocation => allocation.MedicineId == i.MedicineId)
                    .Select(allocation => new PrescriptionBatchAllocationDto(allocation.BatchNumber, allocation.ExpiryDate, allocation.Quantity)).ToList(),
                IsActive = i.Medicine?.IsActive ?? true,
                Dosage = i.Dosage,
                Frequency = i.Frequency,
                DurationDays = i.DurationDays,
                Instructions = i.Instructions
            }).ToList()
        };
    }

    public async Task<PrescriptionDetailDto> ConfirmPurchaseAsync(long prescriptionId)
    {
        await ValidatePrescriptionAccessAsync(prescriptionId);
        var actorUserId = _currentUserService.UserId ?? Guid.Empty;

        using var transaction = await _dbContext.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        try
        {
            var prescription = await _dbContext.Prescriptions
                .Include(p => p.Items)
                    .ThenInclude(i => i.Medicine)
                .FirstOrDefaultAsync(p => p.Id == prescriptionId);

            if (prescription == null)
                throw new NotFoundException("Đơn thuốc không tồn tại.");

            if (PrescriptionExpiryRule.IsExpired(prescription, _dateTimeProvider, _expiryOptions))
                throw new BusinessException("PRESCRIPTION_EXPIRED", "Hết hạn lĩnh thuốc. Đơn thuốc hết hạn, cần kê lại.");

            if (prescription.Status == PrescriptionStatus.ReservedForPurchase)
            {
                return await GetPrescriptionByIdAsync(prescriptionId);
            }

            if (prescription.Status != PrescriptionStatus.Issued)
            {
                throw new BusinessException("INVALID_STATUS", $"Không thể xác nhận mua đơn thuốc ở trạng thái '{prescription.Status}'. Chỉ đơn thuốc 'Issued' mới có thể xác nhận mua.");
            }

            if (prescription.Items == null || prescription.Items.Count == 0)
                throw new BusinessException("EMPTY_PRESCRIPTION", "Đơn thuốc không có danh mục thuốc để mua.");

            // 1. Validate stock
            foreach (var item in prescription.Items)
            {
                var med = item.Medicine ?? await _dbContext.Medicines.FirstOrDefaultAsync(m => m.Id == item.MedicineId);
                if (med == null)
                    throw new NotFoundException($"Thuốc ID #{item.MedicineId} không tồn tại trong hệ thống.");

                if (!med.IsActive)
                    throw new BusinessException("MEDICINE_INACTIVE", $"Thuốc '{med.Name}' đã ngừng hoạt động hoặc ngừng cung cấp, không thể giữ chỗ.");

                if (item.Quantity <= 0)
                    throw new BusinessException("INVALID_QUANTITY", $"Số lượng thuốc '{med.Name}' trong đơn phải lớn hơn 0.");
            }

            // 2. Reserve stock by FEFO, retaining legacy unbatched stock.
            foreach (var item in prescription.Items)
            {
                var med = item.Medicine ?? await _dbContext.Medicines.FirstAsync(m => m.Id == item.MedicineId);
                await _batchAllocator.Deduct(med, item.Quantity, MedicineStockTransactionType.Reservation,
                    prescription.Id, $"Giữ chỗ thuốc chờ thanh toán cho đơn #{prescription.Id}", actorUserId);
            }

            // 3. Update prescription status
            prescription.Status = PrescriptionStatus.ReservedForPurchase;

            // Transition visit to InBilling if currently in ConsultationCompleted or InPharmacy
            var visit = prescription.PatientVisitId.HasValue
                ? await _dbContext.PatientVisits.FirstOrDefaultAsync(v => v.Id == prescription.PatientVisitId.Value)
                : (prescription.AppointmentId.HasValue
                    ? await _dbContext.PatientVisits.FirstOrDefaultAsync(v => v.AppointmentId == prescription.AppointmentId.Value)
                    : null);

            if (visit != null && (visit.Status == VisitStatus.ConsultationCompleted || visit.Status == VisitStatus.InPharmacy))
            {
                visit.Status = VisitStatus.InBilling;
            }

            await _dbContext.SaveChangesAsync();
            await transaction.CommitAsync();

            return await GetPrescriptionByIdAsync(prescriptionId);
        }
        catch (Exception ex) when (IsConcurrencyOrLockException(ex))
        {
            try { await transaction.RollbackAsync(); } catch { }
            throw new ConflictException("PURCHASE_CONFLICT", "Đơn thuốc hoặc dữ liệu tồn kho đang được xử lý bởi phiên làm việc khác. Vui lòng thử lại.");
        }
        catch
        {
            try { await transaction.RollbackAsync(); } catch { }
            throw;
        }
    }

    public async Task<DispensePrescriptionResultDto> DispensePrescriptionAsync(long prescriptionId)
    {
        await ValidatePrescriptionAccessAsync(prescriptionId);
        var actorUserId = _currentUserService.UserId ?? Guid.Empty;

        try
        {
            using var transaction = await _dbContext.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
            try
            {
                var prescription = await _dbContext.Prescriptions
                    .Include(p => p.Items)
                        .ThenInclude(i => i.Medicine)
                    .Include(p => p.Appointment)
                    .FirstOrDefaultAsync(p => p.Id == prescriptionId);

                if (prescription == null)
                    throw new NotFoundException("Đơn thuốc không tồn tại.");

                if (PrescriptionExpiryRule.IsExpired(prescription, _dateTimeProvider, _expiryOptions))
                    throw new BusinessException("PRESCRIPTION_EXPIRED", "Hết hạn lĩnh thuốc. Đơn thuốc hết hạn, cần kê lại.");

                if (prescription.Status == PrescriptionStatus.Dispensed)
                    throw new ConflictException("PRESCRIPTION_ALREADY_DISPENSED", "Đơn thuốc này đã được cấp phát trước đó.");

                if (prescription.Status != PrescriptionStatus.Issued && prescription.Status != PrescriptionStatus.ReservedForPurchase)
                    throw new BusinessException("PRESCRIPTION_NOT_DISPENSABLE", $"Không thể cấp phát đơn thuốc ở trạng thái '{prescription.Status}'.");

                if (prescription.Items == null || prescription.Items.Count == 0)
                    throw new BusinessException("EMPTY_PRESCRIPTION", "Đơn thuốc không có danh mục thuốc để cấp.");

                var paymentEligibility = await _paymentEligibility.EvaluateAsync(prescription.Id);
                foreach (var item in paymentEligibility.Items.Where(item => !item.IsPaidInFull))
                {
                    if (item.PaidQuantity == 0)
                    {
                        throw new BusinessException("PRESCRIPTION_NOT_PAID", $"Thuốc '{item.MedicineName}' trong đơn chưa được thanh toán tại quầy thu ngân.");
                    }

                    throw new BusinessException("PRESCRIPTION_NOT_PAID", $"Thuốc '{item.MedicineName}' chưa được thanh toán đủ số lượng (Đã thanh toán: {item.PaidQuantity}, Cần cấp: {item.RequiredQuantity}).");
                }

                var wasReserved = prescription.Status == PrescriptionStatus.ReservedForPurchase ||
                    await _dbContext.MedicineStockTransactions
                        .Where(t => t.PrescriptionId == prescription.Id &&
                            (t.Type == MedicineStockTransactionType.Reservation || t.Type == MedicineStockTransactionType.ReservationCancelled))
                        .SumAsync(t => (int?)t.QuantityChange) < 0;

                // Validate active status and positive quantity for ALL items (including reserved prescriptions) before dispensing.
                foreach (var item in prescription.Items)
                {
                    var med = item.Medicine ?? await _dbContext.Medicines.FirstOrDefaultAsync(m => m.Id == item.MedicineId);
                    if (med == null)
                        throw new NotFoundException($"Thuốc ID #{item.MedicineId} không tồn tại trong hệ thống.");

                    if (!med.IsActive)
                        throw new BusinessException("MEDICINE_INACTIVE", $"Thuốc '{med.Name}' đã ngừng hoạt động hoặc ngừng cung cấp, không thể cấp phát.");

                    if (item.Quantity <= 0)
                        throw new BusinessException("INVALID_QUANTITY", $"Số lượng thuốc '{med.Name}' trong đơn phải lớn hơn 0.");
                }

                Dictionary<long, int> reallocated = new();
                if (wasReserved)
                    reallocated = await _batchAllocator.ReallocateUnusableReservationsAsync(prescription, actorUserId);

                if (!wasReserved)
                {
                    // Deduct stock by FEFO and log each allocation.
                    foreach (var item in prescription.Items)
                    {
                        var med = item.Medicine ?? await _dbContext.Medicines.FirstAsync(m => m.Id == item.MedicineId);
                        await _batchAllocator.Deduct(med, item.Quantity, MedicineStockTransactionType.Dispense,
                            prescription.Id, $"Cấp phát thuốc cho đơn #{prescription.Id}", actorUserId);
                    }
                }
                else
                {
                    // Already reserved and deducted, record dispense confirmation for non-reallocated portion
                    foreach (var item in prescription.Items)
                    {
                        if (reallocated.TryGetValue(item.MedicineId, out var moved) && moved >= item.Quantity)
                            continue;

                        var med = item.Medicine ?? await _dbContext.Medicines.FirstAsync(m => m.Id == item.MedicineId);
                        _dbContext.MedicineStockTransactions.Add(new MedicineStockTransaction
                        {
                            MedicineId = med.Id,
                            Type = MedicineStockTransactionType.Dispense,
                            QuantityChange = 0,
                            BalanceAfter = med.StockQuantity,
                            PrescriptionId = prescription.Id,
                            ActorUserId = actorUserId,
                            Reason = $"Hoàn tất cấp phát thuốc đã giữ chỗ cho đơn #{prescription.Id}",
                            CreatedAt = _dateTimeProvider.UtcNow
                        });
                    }
                }

                // 3. Update prescription status
                prescription.Status = PrescriptionStatus.Dispensed;
                prescription.DispensedAt = DateTime.UtcNow;
                prescription.DispensedByUserId = actorUserId;
                _dbContext.SystemAuditLogs.Add(new SystemAuditLog
                {
                    UserId = actorUserId, Action = "DISPENSE_PRESCRIPTION", EntityName = "Prescription",
                    EntityId = prescription.Id.ToString(), CreatedAt = _dateTimeProvider.UtcNow,
                    Description = $"Cấp phát thuốc {BusinessDisplay.PrescriptionCode(prescription, _dateTimeProvider)}"
                });

                // Update PatientVisit status
                var visit = prescription.PatientVisitId.HasValue
                    ? await _dbContext.PatientVisits.FirstOrDefaultAsync(v => v.Id == prescription.PatientVisitId.Value)
                    : (prescription.AppointmentId.HasValue
                        ? await _dbContext.PatientVisits.FirstOrDefaultAsync(v => v.AppointmentId == prescription.AppointmentId.Value)
                        : null);

                if (visit != null)
                {
                    await VisitCompletionCoordinator.TryUpdateVisitProgressAsync(
                        visit.Id,
                        _dbContext,
                        DateTime.UtcNow);
                }

                var patientUserId = await _dbContext.Patients
                    .Where(p => p.Id == prescription.PatientId)
                    .Select(p => p.UserId)
                    .FirstOrDefaultAsync();

                if (patientUserId.HasValue && patientUserId.Value != Guid.Empty)
                {
                    var appointmentCode = prescription.Appointment?.DisplayCode ?? visit?.DisplayCode ?? $"#{prescription.AppointmentId}";
                    _dbContext.Notifications.Add(new Notification
                    {
                        UserId = patientUserId.Value,
                        Type = NotificationType.Prescription,
                        Title = "Đơn thuốc đã được phát",
                        Message = $"Đơn thuốc {ClinicManagement.Infrastructure.Common.BusinessDisplay.PrescriptionCode(prescription, _dateTimeProvider)} cho lịch khám {appointmentCode} đã được nhà thuốc cấp phát thành công.",
                        Route = "/patient/prescriptions",
                        RelatedEntityType = "Prescription",
                        RelatedEntityId = prescription.Id.ToString(),
                        DedupeKey = $"rx_dispensed_{prescription.Id}",
                        IsRead = false,
                        CreatedAtUtc = DateTime.UtcNow
                    });
                }

                await _dbContext.SaveChangesAsync();
                await transaction.CommitAsync();

                return new DispensePrescriptionResultDto
                {
                    PrescriptionId = prescription.Id,
                    DispensedAt = prescription.DispensedAt.Value,
                    Message = "Cấp phát thuốc và trừ tồn kho thành công."
                };
            }
            catch (Exception ex) when (IsConcurrencyOrLockException(ex))
            {
                try { await transaction.RollbackAsync(); } catch { }
                throw new ConflictException("DISPENSE_CONFLICT", "Đơn thuốc hoặc dữ liệu tồn kho đang được xử lý bởi phiên làm việc khác. Vui lòng tải lại trang.");
            }
            catch
            {
                try { await transaction.RollbackAsync(); } catch { }
                throw;
            }
        }
        catch (Exception ex) when (IsConcurrencyOrLockException(ex))
        {
            throw new ConflictException("DISPENSE_CONFLICT", "Đơn thuốc hoặc dữ liệu tồn kho đang được xử lý bởi phiên làm việc khác. Vui lòng tải lại trang.");
        }
    }

    private static bool IsConcurrencyOrLockException(Exception ex)
    {
        Exception? current = ex;
        while (current != null)
        {
            if (current is DbUpdateConcurrencyException) return true;
            if (current is SqlException sql && sql.Number is 1205 or 1222 or 3960 or 3961) return true;
            if (current is SqliteException sqlite && sqlite.SqliteErrorCode is 5 or 6) return true;
            current = current.InnerException;
        }
        return false;
    }

    public async Task<PagedResult<StockTransactionDto>> GetStockTransactionsAsync(long? medicineId, int page, int pageSize)
    {
        page = Math.Max(1, page);
        pageSize = pageSize < 1 ? 10 : Math.Min(pageSize, 100);
        var query = from t in _dbContext.MedicineStockTransactions.AsNoTracking()
                    join m in _dbContext.Medicines.AsNoTracking() on t.MedicineId equals m.Id
                    join u in _dbContext.Users.AsNoTracking() on t.ActorUserId equals u.Id into uJoin
                    from actor in uJoin.DefaultIfEmpty()
                    select new
                    {
                        Transaction = t,
                        MedicineCode = m.Code,
                        MedicineName = m.Name,
                        MedicineUnit = m.Unit,
                        ActorName = actor != null ? actor.FullName : "Hệ thống"
                    };

        if (medicineId.HasValue && medicineId.Value > 0)
        {
            query = query.Where(x => x.Transaction.MedicineId == medicineId.Value);
        }

        query = query.OrderByDescending(x => x.Transaction.CreatedAt);

        var totalItems = await query.CountAsync();
        var items = await query
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(x => new StockTransactionDto
            {
                Id = x.Transaction.Id,
                MedicineId = x.Transaction.MedicineId,
                MedicineCode = x.MedicineCode,
                MedicineName = x.MedicineName,
                Unit = x.MedicineUnit,
                Type = x.Transaction.Type.ToString(),
                QuantityChange = x.Transaction.QuantityChange,
                BalanceAfter = x.Transaction.BalanceAfter,
                PrescriptionId = x.Transaction.PrescriptionId,
                PrescriptionCreatedAt = x.Transaction.Prescription != null ? x.Transaction.Prescription.CreatedAt : null,
                PrescriptionCode = x.Transaction.Prescription == null ? null : x.Transaction.Prescription.ShortCode,
                Reason = x.Transaction.Reason,
                ActorName = x.ActorName,
                CreatedAt = x.Transaction.CreatedAt
            })
            .ToListAsync();

        return new PagedResult<StockTransactionDto>(items, totalItems, page, pageSize);
    }

    public async Task AdjustStockAsync(AdjustStockDto request)
    {
        if (request.Type is not (MedicineStockTransactionType.StockIn or MedicineStockTransactionType.Adjustment))
            throw new BusinessException("INVALID_STOCK_TRANSACTION_TYPE", "Loại giao dịch không được phép điều chỉnh thủ công.");
        if (request.Quantity == 0 || (request.Type == MedicineStockTransactionType.StockIn && request.Quantity < 0))
            throw new BusinessException("INVALID_QUANTITY", "Số lượng điều chỉnh phải khác 0; nhập kho phải lớn hơn 0.");
        var actorUserId = _currentUserService.UserId ?? Guid.Empty;
        var today = _dateTimeProvider.VietnamToday;
        var nowUtc = _dateTimeProvider.UtcNow;

        using var transaction = await _dbContext.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        try
        {
            var med = await _dbContext.Medicines.FirstOrDefaultAsync(m => m.Id == request.MedicineId);
            if (med == null) throw new NotFoundException("Thuốc không tồn tại.");

            var qtyChange = request.Quantity;

            if (qtyChange < 0)
            {
                if (!request.BatchId.HasValue || request.BatchId.Value <= 0)
                    throw new BusinessException("BATCH_REQUIRED", "Giảm tồn kho bắt buộc phải chọn lô thuốc còn hạn cụ thể.");

                var batch = await _dbContext.MedicineBatches
                    .FirstOrDefaultAsync(b => b.Id == request.BatchId.Value && b.MedicineId == med.Id);
                if (batch == null)
                    throw new NotFoundException("Lô thuốc không tồn tại cho mặt hàng đã chọn.");
                if (batch.DisposedAt != null)
                    throw new BusinessException("BATCH_ALREADY_DISPOSED", "Lô thuốc đã bị tiêu hủy, không thể điều chỉnh giảm tồn.");
                if (batch.ExpiryDate < today)
                    throw new BusinessException("EXPIRED_BATCH_MUST_USE_DISPOSE", "Lô thuốc đã hết hạn; vui lòng dùng chức năng hủy lô thay vì điều chỉnh giảm tồn.");

                var deductQty = -qtyChange;
                if (deductQty > batch.QuantityRemaining || deductQty > med.StockQuantity)
                    throw new BusinessException("NEGATIVE_STOCK", $"Số lượng giảm ({deductQty}) vượt quá tồn còn lại của lô ({batch.QuantityRemaining}).");

                batch.QuantityRemaining -= deductQty;
                med.StockQuantity -= deductQty;
                med.UpdatedAt = nowUtc;

                _dbContext.MedicineStockTransactions.Add(new MedicineStockTransaction
                {
                    MedicineId = med.Id,
                    MedicineBatchId = batch.Id,
                    Type = request.Type,
                    QuantityChange = qtyChange,
                    BalanceAfter = med.StockQuantity,
                    ActorUserId = actorUserId,
                    Reason = string.IsNullOrWhiteSpace(request.Reason) ? $"Điều chỉnh giảm lô {batch.BatchNumber}" : request.Reason.Trim(),
                    CreatedAt = nowUtc
                });
            }
            else
            {
                MedicineBatch targetBatch;
                if (request.BatchId.HasValue && request.BatchId.Value > 0)
                {
                    var existing = await _dbContext.MedicineBatches
                        .FirstOrDefaultAsync(b => b.Id == request.BatchId.Value && b.MedicineId == med.Id);
                    if (existing == null)
                        throw new NotFoundException("Lô thuốc không tồn tại cho mặt hàng đã chọn.");
                    if (existing.DisposedAt != null)
                        throw new BusinessException("BATCH_ALREADY_DISPOSED", "Lô thuốc đã bị tiêu hủy, không thể nhập thêm.");
                    if (existing.ExpiryDate < today)
                        throw new BusinessException("INVALID_EXPIRY_DATE", "Không thể nhập thêm vào lô thuốc đã hết hạn.");

                    if (qtyChange > int.MaxValue - med.StockQuantity || qtyChange > int.MaxValue - existing.QuantityRemaining)
                        throw new BusinessException("INVALID_QUANTITY", "Số lượng nhập vượt quá giới hạn tồn kho.");

                    if (request.Type == MedicineStockTransactionType.StockIn)
                        existing.QuantityReceived += qtyChange;
                    existing.QuantityRemaining += qtyChange;
                    targetBatch = existing;
                }
                else
                {
                    var batchNumber = request.BatchNumber?.Trim() ?? string.Empty;
                    if (batchNumber.Length is 0 or > 50 || !request.ExpiryDate.HasValue)
                        throw new BusinessException("BATCH_REQUIRED", "Nhập thêm hoặc tăng tồn kho bắt buộc phải gắn số lô và hạn dùng (hoặc chọn lô còn hạn).");
                    if (request.ExpiryDate.Value <= today)
                        throw new BusinessException("INVALID_EXPIRY_DATE", "Hạn dùng lô thuốc phải sau ngày hôm nay.");
                    if (qtyChange > int.MaxValue - med.StockQuantity)
                        throw new BusinessException("INVALID_QUANTITY", "Số lượng nhập vượt quá giới hạn tồn kho.");

                    var duplicate = await _dbContext.MedicineBatches.AnyAsync(b =>
                        b.MedicineId == med.Id && b.BatchNumber == batchNumber && b.ExpiryDate == request.ExpiryDate.Value);
                    if (duplicate)
                        throw new BusinessException("BATCH_EXISTS", "Lô thuốc với số lô và hạn dùng này đã tồn tại.");

                    targetBatch = new MedicineBatch
                    {
                        MedicineId = med.Id,
                        BatchNumber = batchNumber,
                        ExpiryDate = request.ExpiryDate.Value,
                        QuantityReceived = qtyChange,
                        QuantityRemaining = qtyChange,
                        UnitCost = request.UnitCost,
                        ReceivedAt = nowUtc,
                        CreatedByUserId = actorUserId
                    };
                    _dbContext.MedicineBatches.Add(targetBatch);
                }

                med.StockQuantity += qtyChange;
                med.UpdatedAt = nowUtc;

                _dbContext.MedicineStockTransactions.Add(new MedicineStockTransaction
                {
                    MedicineId = med.Id,
                    MedicineBatch = targetBatch,
                    Type = request.Type,
                    QuantityChange = qtyChange,
                    BalanceAfter = med.StockQuantity,
                    ActorUserId = actorUserId,
                    Reason = string.IsNullOrWhiteSpace(request.Reason)
                        ? (request.Type == MedicineStockTransactionType.StockIn ? $"Nhập lô {targetBatch.BatchNumber}" : $"Điều chỉnh tăng lô {targetBatch.BatchNumber}")
                        : request.Reason.Trim(),
                    CreatedAt = nowUtc
                });
            }

            await _dbContext.SaveChangesAsync();
            await transaction.CommitAsync();
        }
        catch (Exception ex) when (IsConcurrencyOrLockException(ex))
        {
            try { await transaction.RollbackAsync(); } catch { }
            throw new ConflictException("STOCK_CONFLICT", "Tồn kho đang được cập nhật bởi phiên làm việc khác. Vui lòng thử lại.");
        }
        catch
        {
            try { await transaction.RollbackAsync(); } catch { }
            throw;
        }
    }

    private async Task ValidatePrescriptionAccessAsync(long prescriptionId)
    {
        var scope = await _dbContext.Prescriptions.AsNoTracking()
            .Where(p => p.Id == prescriptionId)
            .Select(p => new { FacilityId = p.PatientVisit != null ? (long?)p.PatientVisit.FacilityId : p.Appointment != null ? p.Appointment.FacilityId : null })
            .FirstOrDefaultAsync() ?? throw new NotFoundException("Đơn thuốc không tồn tại.");
        var userId = _currentUserService.UserId ?? Guid.Empty;
        if (scope.FacilityId.HasValue && userId != Guid.Empty)
            await _facilityAuthService.ValidateUserFacilityAccessAsync(userId, scope.FacilityId.Value);
    }
}
