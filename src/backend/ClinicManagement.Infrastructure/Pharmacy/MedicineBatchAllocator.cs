using ClinicManagement.Application.Common.Exceptions;
using ClinicManagement.Application.Common.Interfaces;
using ClinicManagement.Domain.Entities;
using ClinicManagement.Domain.Enums;
using ClinicManagement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ClinicManagement.Infrastructure.Pharmacy;

public record MedicineBatchDeduction(long? MedicineBatchId, int Quantity);

// Callers own the stock transaction and SaveChanges, including the medicine rowversion check.
public class MedicineBatchAllocator(AppDbContext db, IDateTimeProvider clock)
{
    public async Task<List<MedicineBatchDeduction>> Deduct(Medicine medicine, int quantity,
        MedicineStockTransactionType type, long? prescriptionId, string reason, Guid actor)
    {
        if (quantity <= 0) throw new BusinessException("INVALID_QUANTITY", "Số lượng thuốc phải lớn hơn 0.");
        var today = clock.VietnamToday;
        var batches = await db.MedicineBatches
            .Where(batch => batch.MedicineId == medicine.Id)
            .OrderBy(batch => batch.ExpiryDate)
            .ThenBy(batch => batch.Id)
            .ToListAsync();
        var unbatched = medicine.StockQuantity - batches.Sum(batch => batch.QuantityRemaining);
        if (unbatched < 0)
            throw new BusinessException("INVALID_BATCH_STOCK", "Tồn kho lô không khớp tổng tồn kho thuốc.");
        var usableBatches = batches.Where(batch => batch.DisposedAt == null && batch.ExpiryDate >= today && batch.QuantityRemaining > 0).ToList();
        var available = usableBatches.Sum(batch => batch.QuantityRemaining) + unbatched;
        if (available < quantity)
            throw new BusinessException("INSUFFICIENT_MEDICINE_STOCK",
                $"Thuốc '{medicine.Name}' không đủ tồn kho còn hạn! Yêu cầu: {quantity}, hiện còn dùng được: {available}.");

        var result = new List<MedicineBatchDeduction>();
        var remaining = quantity;
        void Take(MedicineBatch? batch, int count)
        {
            if (count == 0) return;
            if (batch != null) batch.QuantityRemaining -= count;
            medicine.StockQuantity -= count;
            medicine.UpdatedAt = clock.UtcNow;
            remaining -= count;
            db.MedicineStockTransactions.Add(new MedicineStockTransaction
            {
                MedicineId = medicine.Id, MedicineBatchId = batch?.Id, Type = type,
                QuantityChange = -count, BalanceAfter = medicine.StockQuantity,
                PrescriptionId = prescriptionId, ActorUserId = actor, Reason = reason, CreatedAt = clock.UtcNow
            });
            result.Add(new MedicineBatchDeduction(batch?.Id, count));
        }

        foreach (var batch in usableBatches)
        {
            Take(batch, Math.Min(remaining, batch.QuantityRemaining));
            if (remaining == 0) break;
        }
        Take(null, Math.Min(remaining, unbatched));
        return result;
    }

    public async Task Return(Medicine medicine, long prescriptionId, string reason, Guid actor,
        CancellationToken cancellationToken = default)
    {
        var transactions = await db.MedicineStockTransactions
            .Where(transaction => transaction.PrescriptionId == prescriptionId && transaction.MedicineId == medicine.Id &&
                (transaction.Type == MedicineStockTransactionType.Reservation || transaction.Type == MedicineStockTransactionType.ReservationCancelled))
            .ToListAsync(cancellationToken);
        transactions.AddRange(db.ChangeTracker.Entries<MedicineStockTransaction>()
            .Where(entry => entry.State == EntityState.Added && entry.Entity.PrescriptionId == prescriptionId && entry.Entity.MedicineId == medicine.Id &&
                (entry.Entity.Type == MedicineStockTransactionType.Reservation || entry.Entity.Type == MedicineStockTransactionType.ReservationCancelled))
            .Select(entry => entry.Entity));

        foreach (var group in transactions.GroupBy(transaction => transaction.MedicineBatchId).OrderBy(group => group.Key))
        {
            var quantity = -group.Sum(transaction => transaction.QuantityChange);
            if (quantity <= 0) continue;

            MedicineBatch? batch = null;
            if (group.Key.HasValue)
            {
                batch = await db.MedicineBatches.SingleAsync(
                    b => b.Id == group.Key.Value && b.MedicineId == medicine.Id, cancellationToken);
            }

            if (batch != null && batch.DisposedAt != null)
            {
                // Disposed/recalled batches must never be reopened into active stock; record net-zero disposal for returned reserved units.
                var now = clock.UtcNow;
                db.MedicineStockTransactions.Add(new MedicineStockTransaction
                {
                    MedicineId = medicine.Id, MedicineBatchId = batch.Id, Type = MedicineStockTransactionType.ReservationCancelled,
                    QuantityChange = quantity, BalanceAfter = medicine.StockQuantity + quantity,
                    PrescriptionId = prescriptionId, ActorUserId = actor, Reason = reason, CreatedAt = now
                });
                db.MedicineStockTransactions.Add(new MedicineStockTransaction
                {
                    MedicineId = medicine.Id, MedicineBatchId = batch.Id, Type = MedicineStockTransactionType.Disposal,
                    QuantityChange = -quantity, BalanceAfter = medicine.StockQuantity,
                    PrescriptionId = null, ActorUserId = actor,
                    Reason = $"Lô {batch.BatchNumber} đã tiêu hủy; ghi nhận hủy {quantity} đơn vị giữ chỗ trả về.",
                    CreatedAt = now
                });
                medicine.UpdatedAt = now;
                continue;
            }

            if (batch != null)
                batch.QuantityRemaining += quantity;

            medicine.StockQuantity += quantity;
            medicine.UpdatedAt = clock.UtcNow;
            db.MedicineStockTransactions.Add(new MedicineStockTransaction
            {
                MedicineId = medicine.Id, MedicineBatchId = group.Key, Type = MedicineStockTransactionType.ReservationCancelled,
                QuantityChange = quantity, BalanceAfter = medicine.StockQuantity,
                PrescriptionId = prescriptionId, ActorUserId = actor, Reason = reason, CreatedAt = clock.UtcNow
            });
        }
    }

    public async Task<Dictionary<long, int>> ReallocateUnusableReservationsAsync(Prescription prescription, Guid actor, CancellationToken cancellationToken = default)
    {
        var today = clock.VietnamToday;
        var netByBatch = await db.MedicineStockTransactions
            .Where(t => t.PrescriptionId == prescription.Id && t.MedicineBatchId != null &&
                (t.Type == MedicineStockTransactionType.Reservation || t.Type == MedicineStockTransactionType.ReservationCancelled))
            .GroupBy(t => new { t.MedicineId, BatchId = t.MedicineBatchId!.Value })
            .Select(g => new { g.Key.MedicineId, g.Key.BatchId, NetChange = g.Sum(t => t.QuantityChange) })
            .Where(x => x.NetChange < 0)
            .ToListAsync(cancellationToken);

        var reallocatedByMedicine = new Dictionary<long, int>();
        if (netByBatch.Count == 0) return reallocatedByMedicine;

        var batchIds = netByBatch.Select(x => x.BatchId).Distinct().ToList();
        var batches = await db.MedicineBatches
            .Where(b => batchIds.Contains(b.Id))
            .ToDictionaryAsync(b => b.Id, cancellationToken);

        var unusable = netByBatch
            .Where(x => batches.TryGetValue(x.BatchId, out var b) && (b.ExpiryDate < today || b.DisposedAt != null))
            .ToList();

        if (unusable.Count == 0) return reallocatedByMedicine;

        var medIds = unusable.Select(x => x.MedicineId).Distinct().ToList();
        var medicines = await db.Medicines
            .Where(m => medIds.Contains(m.Id))
            .ToDictionaryAsync(m => m.Id, cancellationToken);
        var allMedBatches = await db.MedicineBatches
            .Where(b => medIds.Contains(b.MedicineId))
            .ToListAsync(cancellationToken);

        // Validate usable replacement stock for every affected medicine before mutating any state.
        foreach (var group in unusable.GroupBy(x => x.MedicineId))
        {
            var med = medicines[group.Key];
            var needed = group.Sum(x => -x.NetChange);
            var medBatches = allMedBatches.Where(b => b.MedicineId == med.Id).ToList();
            var unbatched = med.StockQuantity - medBatches.Sum(b => b.QuantityRemaining);
            if (unbatched < 0)
                throw new BusinessException("INVALID_BATCH_STOCK", "Tồn kho lô không khớp tổng tồn kho thuốc.");
            var usable = medBatches.Where(b => b.DisposedAt == null && b.ExpiryDate >= today && b.QuantityRemaining > 0).Sum(b => b.QuantityRemaining) + unbatched;
            if (usable < needed)
                throw new BusinessException("INSUFFICIENT_MEDICINE_STOCK",
                    $"Lô thuốc đã giữ chỗ cho '{med.Name}' đã hết hạn hoặc bị hủy, và kho không đủ tồn còn hạn để đổi lô (cần {needed}, còn dùng được: {usable}).");
        }

        var now = clock.UtcNow;
        foreach (var group in unusable.GroupBy(x => x.MedicineId))
        {
            var med = medicines[group.Key];
            var totalToReallocate = 0;

            foreach (var entry in group)
            {
                var qty = -entry.NetChange;
                totalToReallocate += qty;
                var oldBatch = batches[entry.BatchId];

                if (oldBatch.DisposedAt != null)
                {
                    db.MedicineStockTransactions.Add(new MedicineStockTransaction
                    {
                        MedicineId = med.Id, MedicineBatchId = oldBatch.Id, Type = MedicineStockTransactionType.ReservationCancelled,
                        QuantityChange = qty, BalanceAfter = med.StockQuantity + qty,
                        PrescriptionId = prescription.Id, ActorUserId = actor,
                        Reason = $"Đổi lô do lô giữ chỗ {oldBatch.BatchNumber} đã tiêu hủy", CreatedAt = now
                    });
                    db.MedicineStockTransactions.Add(new MedicineStockTransaction
                    {
                        MedicineId = med.Id, MedicineBatchId = oldBatch.Id, Type = MedicineStockTransactionType.Disposal,
                        QuantityChange = -qty, BalanceAfter = med.StockQuantity,
                        PrescriptionId = null, ActorUserId = actor,
                        Reason = $"Lô {oldBatch.BatchNumber} đã tiêu hủy; ghi nhận hủy {qty} đơn vị giữ chỗ trả về.", CreatedAt = now
                    });
                }
                else
                {
                    oldBatch.QuantityRemaining += qty;
                    med.StockQuantity += qty;
                    med.UpdatedAt = now;
                    db.MedicineStockTransactions.Add(new MedicineStockTransaction
                    {
                        MedicineId = med.Id, MedicineBatchId = oldBatch.Id, Type = MedicineStockTransactionType.ReservationCancelled,
                        QuantityChange = qty, BalanceAfter = med.StockQuantity,
                        PrescriptionId = prescription.Id, ActorUserId = actor,
                        Reason = $"Hủy giữ chỗ lô hết hạn {oldBatch.BatchNumber} để tự động đổi sang lô còn hạn", CreatedAt = now
                    });
                }
            }

            await Deduct(med, totalToReallocate, MedicineStockTransactionType.Dispense,
                prescription.Id, $"Tự động đổi sang lô còn hạn khi cấp phát đơn #{prescription.Id}", actor);
            reallocatedByMedicine[med.Id] = totalToReallocate;
        }

        return reallocatedByMedicine;
    }
}
