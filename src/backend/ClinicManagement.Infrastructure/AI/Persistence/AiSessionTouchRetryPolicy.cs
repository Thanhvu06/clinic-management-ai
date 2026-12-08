using System;
using Microsoft.Data.SqlClient;
using Microsoft.Data.Sqlite;

namespace ClinicManagement.Infrastructure.AI.Persistence;

internal static class AiSessionTouchRetryPolicy
{
    public const int MaxAttempts = 3;

    private const int SqlServerDeadlockVictim = 1205;
    private const int SqlServerUniqueIndexViolation = 2601;
    private const int SqlServerUniqueConstraintViolation = 2627;
    private const int SqliteBusy = 5;
    private const int SqliteLocked = 6;
    private const int SqliteConstraint = 19;
    private const int SqliteConstraintPrimaryKey = 1555;
    private const int SqliteConstraintUnique = 2067;

    public static bool IsTransientLockConflict(Exception ex)
    {
        for (var current = ex; current != null; current = current.InnerException)
        {
            switch (current)
            {
                case SqlException sql when sql.Number == SqlServerDeadlockVictim:
                case SqliteException sqlite when sqlite.SqliteErrorCode is SqliteBusy or SqliteLocked:
                    return true;
            }
        }

        return false;
    }

    public static bool IsUniqueViolation(Exception ex)
    {
        for (var current = ex; current != null; current = current.InnerException)
        {
            switch (current)
            {
                case SqlException sql when sql.Number is SqlServerUniqueIndexViolation or SqlServerUniqueConstraintViolation:
                    return true;
                case SqliteException sqlite when sqlite.SqliteErrorCode == SqliteConstraint
                    && sqlite.SqliteExtendedErrorCode is SqliteConstraintUnique or SqliteConstraintPrimaryKey:
                    return true;
            }
        }

        return false;
    }

    // Jitter de-synchronises requests that collided so they do not collide again on retry.
    public static TimeSpan BackoffDelay(int attempt) =>
        TimeSpan.FromMilliseconds(20 * (1 << (attempt - 1)) + Random.Shared.Next(0, 40));
}
