using Microsoft.Data.Sqlite;

namespace ClinicManagement.IntegrationTests;

public sealed class SharedFactorySetupConnectionTests
{
    [Fact]
    public void Database_setup_leaves_no_busy_timeout_connection_in_the_app_pool()
    {
        var path = Path.Combine(Path.GetTempPath(), $"clinic_setup_{Guid.NewGuid():N}.db");
        var connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = SqliteOpenMode.ReadWriteCreate,
            DefaultTimeout = 15,
            Pooling = true
        }.ToString();
        try
        {
            CustomWebApplicationFactory.InitializeDatabase(connectionString);

            for (var i = 0; i < 3; i++)
            {
                using var connection = new SqliteConnection(connectionString);
                connection.Open();
                using var command = connection.CreateCommand();
                command.CommandText = "PRAGMA busy_timeout;";
                Assert.Equal(0L, (long)command.ExecuteScalar()!);
            }
        }
        finally
        {
            SqliteConnection.ClearPool(new SqliteConnection(connectionString));
            foreach (var file in new[] { path, $"{path}-shm", $"{path}-wal" })
                if (File.Exists(file)) File.Delete(file);
        }
    }
}
