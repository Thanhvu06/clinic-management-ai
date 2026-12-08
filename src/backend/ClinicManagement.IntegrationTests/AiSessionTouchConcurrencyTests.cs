using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Data.Common;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ClinicManagement.Application.AI.Interfaces;
using ClinicManagement.Domain.Entities;
using ClinicManagement.Infrastructure.AI.Persistence;
using ClinicManagement.Infrastructure.Persistence;
using ClinicManagement.Infrastructure.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging;
using Xunit;

namespace ClinicManagement.IntegrationTests;

public sealed class AiSessionTouchConcurrencyTests
{
    [Fact]
    public async Task TouchSession_ThreeAccountsTwentyConcurrentChats_OnSqlServer_AllAcceptedWithoutStoreWarnings()
    {
        Assert.True(await SqlServerTestHelper.IsSqlServerAvailableAsync(), "SQL Server/LocalDB is required for this test.");
        var database = $"ClinicAiTouch_{Guid.NewGuid():N}";
        await SqlServerTestHelper.CreateDatabaseAsync(database);
        try
        {
            var options = SqlServerTestHelper.CreateSqlServerOptions(SqlServerTestHelper.GetTestDatabaseConnectionString(database));
            await using (var setup = new AppDbContext(options))
            {
                await setup.Database.MigrateAsync();
            }

            var logger = new CapturingLogger();
            var users = Enumerable.Range(0, 3).Select(_ => Guid.NewGuid()).ToArray();
            var chats = users.SelectMany(user => Enumerable.Range(0, 20).Select(i => (User: user, SessionId: $"sess_touch_{Guid.NewGuid():N}", Index: i))).ToArray();
            var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

            var pending = chats.Select(async chat =>
            {
                await start.Task;
                var first = await TouchAsync(options, logger, chat.SessionId, chat.User, null);
                var final = await TouchAsync(options, logger, chat.SessionId, chat.User, $"draft_{chat.Index}");
                return new[] { first, final };
            }).ToArray();
            start.SetResult();
            var results = await Task.WhenAll(pending);

            var all = results.SelectMany(r => r).ToArray();
            var rejected = all.Where(r => !r.IsAccepted).Select(r => $"{r.ErrorCode}: {r.ErrorMessage}").ToArray();
            Assert.True(rejected.Length == 0, string.Join(Environment.NewLine, rejected));
            Assert.Empty(logger.Warnings);

            await using var verify = new AppDbContext(options);
            var sessionIds = chats.Select(c => c.SessionId).ToArray();
            var rows = await verify.AiSessions.AsNoTracking().Where(s => sessionIds.Contains(s.SessionId)).ToListAsync();
            Assert.Equal(60, rows.Count);
            Assert.All(rows, row => Assert.StartsWith("draft_", row.ActiveDraftId));
        }
        finally
        {
            await SqlServerTestHelper.DropDatabaseAsync(database);
        }
    }

    [Fact]
    public async Task TouchSession_OnSqlServer_StillRejectsExpiredInactiveAndForeignOwnerRows()
    {
        Assert.True(await SqlServerTestHelper.IsSqlServerAvailableAsync(), "SQL Server/LocalDB is required for this test.");
        var database = $"ClinicAiTouchReject_{Guid.NewGuid():N}";
        await SqlServerTestHelper.CreateDatabaseAsync(database);
        try
        {
            var options = SqlServerTestHelper.CreateSqlServerOptions(SqlServerTestHelper.GetTestDatabaseConnectionString(database));
            await using (var setup = new AppDbContext(options))
            {
                await setup.Database.MigrateAsync();
            }

            await AssertInvalidSessionsRejectedAsync(options);
        }
        finally
        {
            await SqlServerTestHelper.DropDatabaseAsync(database);
        }
    }

    [Fact]
    public async Task TouchSession_OnSqlite_StillRejectsExpiredInactiveAndForeignOwnerRows()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;
        await using (var setup = new AppDbContext(options))
        {
            await setup.Database.EnsureCreatedAsync();
        }

        await AssertInvalidSessionsRejectedAsync(options);
    }

    [Fact]
    public async Task TouchSession_ExistingSession_RetriesBusyUpdate_ThenRefreshesTimestamp()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var interceptor = new FailingAiSessionWriteInterceptor("UPDATE", failures: 2);
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).AddInterceptors(interceptor).Options;
        await using (var setup = new AppDbContext(options))
        {
            await setup.Database.EnsureCreatedAsync();
        }

        var logger = new CapturingLogger();
        var userId = Guid.NewGuid();
        var sessionId = $"sess_{Guid.NewGuid():N}";
        Assert.True((await TouchAsync(options, logger, sessionId, userId, null)).IsAccepted);
        await SetLastActiveAsync(options, sessionId, userId, DateTime.UtcNow.AddHours(-1));

        interceptor.Arm();
        var result = await TouchAsync(options, logger, sessionId, userId, "draft_retry");

        Assert.True(result.IsAccepted);
        Assert.Equal(3, interceptor.Attempts);
        Assert.Empty(logger.Warnings);
        await using var verify = new AppDbContext(options);
        var row = await verify.AiSessions.AsNoTracking().SingleAsync(s => s.SessionId == sessionId && s.UserId == userId);
        Assert.Equal("draft_retry", row.ActiveDraftId);
        Assert.True(row.LastActiveAtUtc > DateTime.UtcNow.AddMinutes(-5));
    }

    [Fact]
    public async Task TouchSession_ExistingSession_PersistentBusyUpdate_LogsWarningButAcceptsValidSession()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var interceptor = new FailingAiSessionWriteInterceptor("UPDATE", failures: int.MaxValue);
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).AddInterceptors(interceptor).Options;
        await using (var setup = new AppDbContext(options))
        {
            await setup.Database.EnsureCreatedAsync();
        }

        var logger = new CapturingLogger();
        var userId = Guid.NewGuid();
        var sessionId = $"sess_{Guid.NewGuid():N}";
        Assert.True((await TouchAsync(options, logger, sessionId, userId, null)).IsAccepted);

        interceptor.Arm();
        var result = await TouchAsync(options, logger, sessionId, userId, null);

        Assert.True(result.IsAccepted);
        Assert.Equal(3, interceptor.Attempts);
        Assert.Single(logger.Warnings);
    }

    [Fact]
    public async Task TouchSession_NewSession_PersistentBusyInsert_LogsWarningButAcceptsChat()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var interceptor = new FailingAiSessionWriteInterceptor("INSERT", failures: int.MaxValue);
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).AddInterceptors(interceptor).Options;
        await using (var setup = new AppDbContext(options))
        {
            await setup.Database.EnsureCreatedAsync();
        }

        var logger = new CapturingLogger();
        interceptor.Arm();
        var result = await TouchAsync(options, logger, $"sess_{Guid.NewGuid():N}", Guid.NewGuid(), null);

        Assert.True(result.IsAccepted);
        Assert.Equal(3, interceptor.Attempts);
        Assert.Single(logger.Warnings);
    }

    private static async Task AssertInvalidSessionsRejectedAsync(DbContextOptions<AppDbContext> options)
    {
        var logger = new CapturingLogger();
        var owner = Guid.NewGuid();
        var other = Guid.NewGuid();
        var expiredSession = $"sess_expired_{Guid.NewGuid():N}";
        var inactiveSession = $"sess_inactive_{Guid.NewGuid():N}";
        var now = DateTime.UtcNow;

        await using (var seed = new AppDbContext(options))
        {
            seed.AiSessions.AddRange(
                new AiSession { SessionId = expiredSession, UserId = owner, CreatedAtUtc = now.AddDays(-2), LastActiveAtUtc = now.AddDays(-2), ExpiresAtUtc = now.AddMinutes(-1), IsActive = true },
                new AiSession { SessionId = inactiveSession, UserId = owner, CreatedAtUtc = now, LastActiveAtUtc = now, ExpiresAtUtc = now.AddHours(1), IsActive = false });
            await seed.SaveChangesAsync();
        }

        var expired = await TouchAsync(options, logger, expiredSession, owner, null);
        Assert.False(expired.IsAccepted);
        Assert.Equal("SESSION_EXPIRED", expired.ErrorCode);

        var inactive = await TouchAsync(options, logger, inactiveSession, owner, null);
        Assert.False(inactive.IsAccepted);
        Assert.Equal("SESSION_EXPIRED", inactive.ErrorCode);

        var foreign = await TouchAsync(options, logger, expiredSession, other, null);
        Assert.True(foreign.IsAccepted);
        var anonymous = await TouchAsync(options, logger, expiredSession, null, null);
        Assert.True(anonymous.IsAccepted);

        var ownerAgain = await TouchAsync(options, logger, expiredSession, owner, null);
        Assert.False(ownerAgain.IsAccepted);
        Assert.Equal("SESSION_EXPIRED", ownerAgain.ErrorCode);

        await using var verify = new AppDbContext(options);
        var ownerRow = await verify.AiSessions.AsNoTracking().SingleAsync(s => s.SessionId == expiredSession && s.UserId == owner);
        Assert.True(ownerRow.ExpiresAtUtc <= now);
        Assert.Equal(3, await verify.AiSessions.CountAsync(s => s.SessionId == expiredSession));

        var invalid = await TouchAsync(options, logger, "   ", owner, null);
        Assert.False(invalid.IsAccepted);
        Assert.Equal("INVALID_SESSION", invalid.ErrorCode);
        Assert.Empty(logger.Warnings);
    }

    private static async Task<AiSessionTouchResult> TouchAsync(DbContextOptions<AppDbContext> options, CapturingLogger logger, string sessionId, Guid? userId, string? draftId)
    {
        await using var db = new AppDbContext(options);
        var store = new EfAiSessionSnapshotStore(db, new DateTimeProvider(), logger);
        return await store.TouchSessionAsync(sessionId, userId, draftId, 1, null);
    }

    private static async Task SetLastActiveAsync(DbContextOptions<AppDbContext> options, string sessionId, Guid userId, DateTime lastActive)
    {
        await using var db = new AppDbContext(options);
        var row = await db.AiSessions.SingleAsync(s => s.SessionId == sessionId && s.UserId == userId);
        row.LastActiveAtUtc = lastActive;
        await db.SaveChangesAsync();
    }

    private sealed class CapturingLogger : ILogger<EfAiSessionSnapshotStore>
    {
        public ConcurrentQueue<string> Warnings { get; } = new();

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (logLevel >= LogLevel.Warning)
            {
                Warnings.Enqueue($"{logLevel}: {formatter(state, exception)} {exception?.GetBaseException().Message}");
            }
        }
    }

    // Simulates SQLITE_BUSY on AiSessions writes so retry and fail-open paths run deterministically.
    private sealed class FailingAiSessionWriteInterceptor(string verb, int failures) : DbCommandInterceptor
    {
        private int _remaining;
        private int _attempts;
        private volatile bool _armed;

        public int Attempts => _attempts;

        public void Arm()
        {
            _remaining = failures;
            _attempts = 0;
            _armed = true;
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            ThrowIfTargeted(command);
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            ThrowIfTargeted(command);
            return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
        }

        private void ThrowIfTargeted(DbCommand command)
        {
            if (!_armed || !command.CommandText.Contains(verb, StringComparison.OrdinalIgnoreCase) || !command.CommandText.Contains("AiSessions", StringComparison.Ordinal))
            {
                return;
            }

            Interlocked.Increment(ref _attempts);
            if (Interlocked.Decrement(ref _remaining) >= 0)
            {
                throw new SqliteException("database is locked", 5);
            }
        }
    }
}
