using ClinicManagement.Application.Common.Exceptions;
using ClinicManagement.Infrastructure.Pharmacy;
using Microsoft.EntityFrameworkCore;

namespace ClinicManagement.Infrastructure.Appointments;

public partial class DoctorAppointmentService
{
    private async Task ValidatePrescriptionStockAsync(IEnumerable<(long MedicineId, int Quantity)> items)
    {
        var totals = items.GroupBy(item => item.MedicineId)
            .ToDictionary(group => group.Key, group => group.Sum(item => (long)item.Quantity));
        var stock = await _dbContext.Medicines.AsNoTracking()
            .Where(medicine => totals.Keys.Contains(medicine.Id))
            .WithUsableStock(_dbContext, _dateTimeProvider.VietnamToday)
            .ToDictionaryAsync(item => item.Medicine.Id, item => new { item.Medicine.Name, item.Quantity });

        foreach (var (id, quantity) in totals)
        {
            if (!stock.TryGetValue(id, out var medicine))
                throw new NotFoundException($"Thuốc có mã {id} không tồn tại.");
            var available = Math.Max(0, medicine.Quantity);
            if (quantity > available)
                throw new BusinessException("INSUFFICIENT_MEDICINE_STOCK",
                    $"Thuốc '{medicine.Name}': yêu cầu {quantity}, tồn khả dụng còn {available}.");
        }
    }
}
