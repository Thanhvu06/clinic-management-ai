using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace ClinicManagement.IntegrationTests;

// busy_timeout is per connection; setting it once when the database is created does not reach the app's connections.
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
