using System;
using System.Threading;
using System.Threading.Tasks;
using ClinicManagement.Application.Common.Exceptions;
using ClinicManagement.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace ClinicManagement.Infrastructure.Appointments;

internal static class StaffActionRetry
{
    // Serializable range locks make two staff actions on neighbouring slots deadlock; the loser retries on fresh state.
    public static async Task RunAsync(AppDbContext db, Func<Task> operation, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await operation();
                return;
            }
            catch (Exception ex) when (IsContention(ex))
            {
                db.ChangeTracker.Clear();
                if (attempt == 3)
                    throw new ConflictException("APPOINTMENT_CONCURRENT_UPDATE", "Lịch hẹn vừa được người khác cập nhật, vui lòng tải lại và thử lại.");
                await Task.Delay(40 * attempt, cancellationToken);
            }
        }
    }

    private static bool IsContention(Exception ex)
    {
        for (var current = ex; current != null; current = current.InnerException)
        {
            if (current is DbUpdateConcurrencyException || current is SqlException { Number: 1205 })
                return true;
            // SQLite (integration tests) reports lock contention as SQLITE_BUSY (5) or SQLITE_LOCKED (6).
            if (current.GetType().Name == "SqliteException"
                && current.GetType().GetProperty("SqliteErrorCode")?.GetValue(current) is 5 or 6)
                return true;
        }
        return false;
    }
}
