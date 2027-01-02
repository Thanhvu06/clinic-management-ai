using ClinicManagement.Application.Common.Expiry;
using ClinicManagement.Application.Common.Interfaces;
using ClinicManagement.Domain.Entities;
using ClinicManagement.Domain.Enums;
using ClinicManagement.Infrastructure.Common;
using ClinicManagement.Infrastructure.Persistence;
using ClinicManagement.Infrastructure.Pharmacy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ClinicManagement.Infrastructure.Expiry;

public sealed class PrescriptionExpiryRule(AppDbContext db, IDateTimeProvider clock, IOptions<ExpiryRulesOptions> options)
    : ExpiryRule(db, clock, options)
{
    public static bool IsExpired(Prescription p, IDateTimeProvider clock, ExpiryRulesOptions options) =>
        p.Status == PrescriptionStatus.Expired || p.Status == PrescriptionStatus.Issued && p.CreatedAt <= clock.UtcNow.AddDays(-options.PrescriptionDays);

    protected override async Task<int> ApplyBatchAsync(CancellationToken ct)
    {
        var cutoff = Clock.UtcNow.AddDays(-Options.PrescriptionDays);
        var processed = 0;

        // 1. Expire unreserved Issued prescriptions
        var issuedItems = await Db.Prescriptions
            .Include(p => p.Patient)
            .Where(p => p.Status == PrescriptionStatus.Issued && p.CreatedAt <= cutoff)
            .OrderBy(p => p.Id)
            .Take(Options.BatchSize)
            .ToListAsync(ct);

        foreach (var p in issuedItems)
        {
            p.Status = PrescriptionStatus.Expired;
            var code = BusinessDisplay.PrescriptionCode(p, Clock);
            Audit(nameof(Prescription), p.Id, code, "Hết hạn lĩnh thuốc");
            Notify(p.Patient?.UserId, NotificationType.Prescription, nameof(Prescription), p.Id, code, "Hết hạn lĩnh thuốc, cần kê lại", "/patient/prescriptions");
            processed++;
        }

        // 2. Handle overdue ReservedForPurchase prescriptions
        var remainingCapacity = Math.Max(0, Options.BatchSize - processed);
        if (remainingCapacity == 0) return processed;

        var reservedCandidates = await Db.Prescriptions
            .Include(p => p.Patient)
            .Include(p => p.PatientVisit)
            .Include(p => p.Appointment)
            .Where(p => p.Status == PrescriptionStatus.ReservedForPurchase && p.CreatedAt <= cutoff)
            .OrderBy(p => p.Id)
            .Take(remainingCapacity)
            .ToListAsync(ct);

        if (reservedCandidates.Count == 0) return processed;

        var activeRxInvoiceItems = await Db.InvoiceItems.AsNoTracking()
            .Where(ii => !ii.IsCancelled && ii.Invoice.Status != InvoiceStatus.Cancelled &&
                (ii.ReferenceType == PrescriptionItemBillingReference.ModernReferenceType ||
                 ii.ReferenceType == PrescriptionItemBillingReference.LegacyReferenceType))
            .Select(ii => new { ii.ReferenceType, ii.ReferenceId, ii.Invoice.Status })
            .ToListAsync(ct);

        var allocator = new MedicineBatchAllocator(Db, Clock);

        foreach (var p in reservedCandidates)
        {
            var matchingStatuses = activeRxInvoiceItems
                .Where(ii => PrescriptionItemBillingReference.MatchesPrescription(ii.ReferenceType, ii.ReferenceId, p.Id))
                .Select(ii => ii.Status)
                .ToList();

            if (matchingStatuses.Any(s => s == InvoiceStatus.Paid))
                continue;

            var code = BusinessDisplay.PrescriptionCode(p, Clock);

            if (matchingStatuses.Any(s => s == InvoiceStatus.Unpaid))
            {
                // Has unpaid invoice: do NOT auto-cancel or release stock; notify reception once.
                var facilityId = p.PatientVisit?.FacilityId ?? p.Appointment?.FacilityId;
                var recipients = await ReceptionRecipients(facilityId).ToListAsync(ct);
                var notifiedAny = false;
                foreach (var recipientId in recipients)
                {
                    var key = $"expiry-reserved-rx-unpaid-{p.Id}-{recipientId}";
                    if (Db.Notifications.Local.Any(n => n.DedupeKey == key) ||
                        await Db.Notifications.AnyAsync(n => n.DedupeKey == key, ct))
                        continue;

                    Db.Notifications.Add(new Notification
                    {
                        UserId = recipientId,
                        Type = NotificationType.Invoice,
                        Title = "Đơn giữ chỗ quá hạn có hóa đơn chưa thu",
                        Message = $"Đơn thuốc giữ chỗ {code} đã quá hạn nhưng còn hóa đơn chưa thanh toán. Lễ tân vui lòng kiểm tra hoặc hủy hóa đơn để nhả kho.",
                        Route = "/reception/billing",
                        RelatedEntityType = nameof(Prescription),
                        RelatedEntityId = p.Id.ToString(),
                        CreatedAtUtc = Clock.UtcNow,
                        DedupeKey = key
                    });
                    notifiedAny = true;
                }

                if (notifiedAny)
                    Audit(nameof(Prescription), p.Id, code, "Cảnh báo lễ tân: đơn giữ chỗ quá hạn có hóa đơn chưa thanh toán");
                continue;
            }

            // No active invoice -> automatically expire and release reserved stock back to batches.
            var reservedMedicineIds = await Db.MedicineStockTransactions
                .Where(t => t.PrescriptionId == p.Id &&
                    (t.Type == MedicineStockTransactionType.Reservation || t.Type == MedicineStockTransactionType.ReservationCancelled))
                .Select(t => t.MedicineId)
                .Distinct()
                .ToListAsync(ct);

            if (reservedMedicineIds.Count > 0)
            {
                var medicines = await Db.Medicines
                    .Where(m => reservedMedicineIds.Contains(m.Id))
                    .ToListAsync(ct);
                foreach (var med in medicines)
                {
                    await allocator.Return(med, p.Id, $"Tự động hủy giữ chỗ do đơn thuốc {code} quá hạn chưa lập hóa đơn", Guid.Empty, ct);
                }
            }

            p.Status = PrescriptionStatus.Expired;
            Audit(nameof(Prescription), p.Id, code, "Hết hạn giữ chỗ thuốc chưa lập hóa đơn, đã tự động nhả kho");
            Notify(p.Patient?.UserId, NotificationType.Prescription, nameof(Prescription), p.Id, code, "Hết hạn lĩnh thuốc, cần kê lại", "/patient/prescriptions");
            processed++;
        }

        return processed;
    }
}
