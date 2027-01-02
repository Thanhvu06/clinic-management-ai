using ClinicManagement.Application.Billing.DTOs;
using ClinicManagement.Application.Common.Exceptions;
using ClinicManagement.Domain.Entities;
using ClinicManagement.Domain.Enums;
using Microsoft.Data.SqlClient;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace ClinicManagement.Infrastructure.Billing;

public partial class BillingService
{
    public async Task<InvoiceDetailDto> CancelInvoiceAsync(long invoiceId, string reason, Guid cancelledByUserId, CancellationToken cancellationToken = default)
    {
        await _facilityAuthService.ValidateInvoiceAccessAsync(cancelledByUserId, invoiceId, cancellationToken);
        if (string.IsNullOrWhiteSpace(reason))
            throw new BusinessException("REASON_REQUIRED", "Vui lòng nhập lý do hủy hóa đơn.");

        var preCheck = await _dbContext.Invoices
            .AsNoTracking()
            .Where(i => i.Id == invoiceId)
            .Select(i => new { i.Id, i.Status })
            .FirstOrDefaultAsync(cancellationToken);

        if (preCheck == null)
            throw new NotFoundException("Hóa đơn không tồn tại.");

        if (preCheck.Status == InvoiceStatus.Paid)
            throw new BusinessException("CANNOT_CANCEL_PAID", "Không thể hủy hóa đơn đã thanh toán.");

        if (preCheck.Status == InvoiceStatus.Cancelled)
            throw new BusinessException("ALREADY_CANCELLED", "Hóa đơn này đã bị hủy trước đó.");

        var trimmedReason = reason.Trim();
        var executionStrategy = _dbContext.Database.CreateExecutionStrategy();

        await executionStrategy.ExecuteAsync(async () =>
        {
            await using var transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);
            try
            {
                var cancelledAtUtc = _dateTimeProvider.UtcNow;

                var updatedRows = await _dbContext.Invoices
                    .Where(i => i.Id == invoiceId && i.Status == InvoiceStatus.Unpaid)
                    .ExecuteUpdateAsync(setters => setters
                        .SetProperty(i => i.Status, InvoiceStatus.Cancelled)
                        .SetProperty(i => i.CancelledAtUtc, (DateTime?)cancelledAtUtc)
                        .SetProperty(i => i.CancellationReason, (string?)trimmedReason),
                        cancellationToken);

                if (updatedRows != 1)
                    throw new ConflictException("INVOICE_CANCEL_CONFLICT", "Hóa đơn vừa được thanh toán hoặc hủy bởi một yêu cầu khác. Vui lòng tải lại dữ liệu.");

                await _dbContext.InvoiceItems
                    .Where(ii => ii.InvoiceId == invoiceId && !ii.IsCancelled)
                    .ExecuteUpdateAsync(setters => setters.SetProperty(ii => ii.IsCancelled, true), cancellationToken);

                var invoice = await _dbContext.Invoices
                    .Include(i => i.Patient)
                    .Include(i => i.Items)
                    .AsNoTracking()
                    .FirstAsync(i => i.Id == invoiceId, cancellationToken);

                await CancelPackageRegistrationAsync(invoice, cancellationToken);
                await ReleaseCancelledInvoiceReservationsAsync(invoice, cancelledByUserId, cancellationToken);

                _dbContext.SystemAuditLogs.Add(new SystemAuditLog
                {
                    UserId = cancelledByUserId,
                    Action = "CANCEL_INVOICE",
                    EntityName = "Invoice",
                    EntityId = invoice.Id.ToString(),
                    Description = $"Hủy hóa đơn #{invoice.DisplayCode}. Lý do: {trimmedReason}",
                    CreatedAt = cancelledAtUtc
                });

                if (invoice.Patient.UserId.HasValue)
                {
                    var dedupeKey = $"inv_cancelled_{invoice.Id}";
                    var notifExists = await _dbContext.Notifications
                        .AnyAsync(n => n.DedupeKey == dedupeKey, cancellationToken);
                    if (!notifExists)
                    {
                        _dbContext.Notifications.Add(new Notification
                        {
                            UserId = invoice.Patient.UserId.Value,
                            Type = NotificationType.Invoice,
                            Title = "Hóa đơn đã bị hủy",
                            Message = $"Hóa đơn #{invoice.DisplayCode} đã bị hủy. Lý do: {trimmedReason}.",
                            Route = "/patient/invoices",
                            RelatedEntityType = "Invoice",
                            RelatedEntityId = invoice.Id.ToString(),
                            DedupeKey = dedupeKey,
                            IsRead = false,
                            CreatedAtUtc = cancelledAtUtc
                        });
                    }
                }

                await _dbContext.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            }
            catch (Exception ex) when (IsBillingContentionException(ex))
            {
                await transaction.RollbackAsync(cancellationToken);
                _dbContext.ChangeTracker.Clear();
                throw new ConflictException("INVOICE_CANCEL_CONFLICT", "Hóa đơn vừa được xử lý bởi một yêu cầu khác. Vui lòng tải lại dữ liệu.");
            }
            catch
            {
                await transaction.RollbackAsync(cancellationToken);
                _dbContext.ChangeTracker.Clear();
                throw;
            }
        });

        return await GetInvoiceDetailAsync(invoiceId, cancellationToken);
    }

    private async Task CancelPackageRegistrationAsync(Invoice invoice, CancellationToken cancellationToken)
    {
        if (invoice.HealthPackageRegistrationId is not { } id) return;
        var registration = await _dbContext.HealthPackageRegistrations.SingleAsync(r => r.Id == id, cancellationToken);
        registration.Status = HealthPackageRegistrationStatus.Cancelled;
        registration.CancellationReason = invoice.CancellationReason;
        registration.UpdatedAt = _dateTimeProvider.UtcNow;
    }

    private static bool IsBillingContentionException(Exception ex)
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
}
