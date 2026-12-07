using ClinicManagement.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace ClinicManagement.IntegrationTests;

public sealed class SqliteBusyTimeoutTests(SqliteWaitingWritersFactory waiting, CustomWebApplicationFactory shared)
    : IClassFixture<SqliteWaitingWritersFactory>, IClassFixture<CustomWebApplicationFactory>
{
    [Fact]
    public async Task Waiting_writer_connections_are_unpooled_and_wait_for_a_busy_writer()
    {
        for (var i = 0; i < 3; i++)
        {
            var (pooling, busyTimeout) = await ReadAsync(waiting);
            Assert.False(pooling);
            Assert.Equal(SqliteBusyTimeoutInterceptor.BusyTimeoutMilliseconds, busyTimeout);
        }
    }

    [Fact]
    public async Task Shared_factory_keeps_reporting_busy_writers_immediately()
    {
        var (pooling, busyTimeout) = await ReadAsync(shared);

        Assert.True(pooling);
        Assert.Equal(0, busyTimeout);
    }

    private static async Task<(bool Pooling, long BusyTimeout)> ReadAsync(CustomWebApplicationFactory factory)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var pooling = new SqliteConnectionStringBuilder(db.Database.GetConnectionString()).Pooling;
        await db.Database.OpenConnectionAsync();
        try
        {
            await using var command = db.Database.GetDbConnection().CreateCommand();
            command.CommandText = "PRAGMA busy_timeout;";
            return (pooling, (long)(await command.ExecuteScalarAsync())!);
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
    }
}
