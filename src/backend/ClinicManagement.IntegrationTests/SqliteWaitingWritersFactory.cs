namespace ClinicManagement.IntegrationTests;

// For tests in which every concurrent writer must succeed (concurrent patient registration and intake).
// Without a busy timeout their BEGIN IMMEDIATE fails at once with SQLITE_BUSY, and a pooled handle that hit it
// can go back with an open statement or transaction and fail the next request on Open
// ("cannot start a transaction within a transaction", "unable to delete/modify collation sequence").
public sealed class SqliteWaitingWritersFactory : CustomWebApplicationFactory
{
    protected override bool WaitForBusyWriters => true;
}
