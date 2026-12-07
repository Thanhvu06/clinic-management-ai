using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace ClinicManagement.IntegrationTests;

// busy_timeout is per connection, so setting it once at database creation leaves the app's pooled
// connections without it. Their BEGIN IMMEDIATE then returns SQLITE_BUSY to Microsoft.Data.Sqlite,
// whose retry can fail with "cannot start a transaction within a transaction" under concurrent writes.
internal sealed class SqliteBusyTimeoutInterceptor : DbConnectionInterceptor
{
    internal const int BusyTimeoutMilliseconds = 15000;
    internal static readonly SqliteBusyTimeoutInterceptor Instance = new();

    public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData)
    {
        using var command = CreateCommand(connection);
        command.ExecuteNonQuery();
    }

    public override async Task ConnectionOpenedAsync(DbConnection connection, ConnectionEndEventData eventData,
        CancellationToken cancellationToken = default)
    {
        await using var command = CreateCommand(connection);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static DbCommand CreateCommand(DbConnection connection)
    {
        var command = connection.CreateCommand();
        command.CommandText = $"PRAGMA busy_timeout = {BusyTimeoutMilliseconds};";
        return command;
    }
}
