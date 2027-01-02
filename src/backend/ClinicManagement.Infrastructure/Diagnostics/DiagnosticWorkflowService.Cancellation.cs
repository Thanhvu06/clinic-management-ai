using ClinicManagement.Application.Common.Exceptions;
using ClinicManagement.Application.Diagnostics.DTOs;
using ClinicManagement.Domain.Entities;
using ClinicManagement.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace ClinicManagement.Infrastructure.Diagnostics;

public partial class DiagnosticWorkflowService
{
    public async Task<DiagnosticOrderDto> CancelOrderAsync(long orderId, CancelDiagnosticOrderRequest? request)
    {
        var doctor = await GetCurrentDoctorAsync();
        var userId = GetUserId();

        var order = await _dbContext.DiagnosticOrders
            .Include(o => o.Items)
            .FirstOrDefaultAsync(o => o.Id == orderId && o.OrderingDoctorId == doctor.Id);

        if (order == null)
            throw new NotFoundException("Phiếu chỉ định không tồn tại hoặc không thuộc quyền quản lý.");

        if (order.Status != DiagnosticOrderStatus.Ordered)
            throw new BusinessException("CANNOT_CANCEL", "Không thể hủy phiếu chỉ định khi kỹ thuật viên đã tiếp nhận hoặc hoàn tất.");

        var itemIds = order.Items.Select(i => i.Id).ToList();
        if (itemIds.Count > 0)
        {
            var hasPaidInvoice = await _dbContext.InvoiceItems.AsNoTracking()
                .AnyAsync(ii => !ii.IsCancelled
                    && ii.ReferenceType == "DiagnosticItem"
                    && itemIds.Contains(ii.ReferenceId)
                    && ii.Invoice.Status == InvoiceStatus.Paid);

            if (hasPaidInvoice)
                throw new BusinessException("DIAGNOSTIC_ORDER_PAID",
                    "Phiếu chỉ định đã được thanh toán, không thể hủy tại phòng khám. Vui lòng hướng dẫn bệnh nhân ra quầy thu ngân để xử lý.");
        }

        if (request?.RowVersion != null)
        {
            ValidateRowVersion(order.RowVersion, request.RowVersion);
        }

        order.Status = DiagnosticOrderStatus.Cancelled;
        order.CancelledAtUtc = _dateTimeProvider.UtcNow;
        if (!string.IsNullOrWhiteSpace(request?.Reason))
        {
            order.Note = string.IsNullOrWhiteSpace(order.Note)
                ? $"Lý do hủy: {request.Reason.Trim()}"
                : $"{order.Note} (Lý do hủy: {request.Reason.Trim()})";
        }

        foreach (var item in order.Items)
        {
            item.Status = DiagnosticItemStatus.Cancelled;
            item.RowVersion = Guid.NewGuid().ToByteArray();
        }

        order.RowVersion = Guid.NewGuid().ToByteArray();

        _dbContext.SystemAuditLogs.Add(new SystemAuditLog
        {
            UserId = userId,
            Action = "DiagnosticOrderCancelled",
            EntityName = "DiagnosticOrder",
            EntityId = order.Id.ToString(),
            Description = $"Bác sĩ hủy phiếu chỉ định #{order.DisplayCode}.",
            CreatedAt = _dateTimeProvider.UtcNow
        });

        var visit = await FindOrderVisitAsync(order);
        if (visit?.Status == VisitStatus.WaitingForDiagnostics)
        {
            var remaining = await RemainingVisitOrderStatusesAsync(visit, order.Id);
            if (remaining.Count == 0) visit.Status = VisitStatus.InConsultation;
            else if (remaining.All(status => status == DiagnosticOrderStatus.Completed)) visit.Status = VisitStatus.ResultsReady;
            visit.UpdatedAtUtc = _dateTimeProvider.UtcNow;
        }

        try
        {
            await _dbContext.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new ConflictException("Dữ liệu phiếu chỉ định đã bị thay đổi bởi phiên làm việc khác. Vui lòng tải lại trang.");
        }

        return (await GetOrderDtoByIdAsync(orderId))!;
    }
}
