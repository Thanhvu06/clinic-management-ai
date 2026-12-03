using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using ClinicManagement.Application.Common.Interfaces;
using ClinicManagement.Infrastructure.Persistence;
using ClinicManagement.Infrastructure.Services;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection.Extensions;

internal sealed class SurveyHost(DateTime utcNow) : WebApplicationFactory<global::Program>
{
    public static async Task Main(string[] args)
    {
        var database = Environment.GetEnvironmentVariable("SURVEY_DB_NAME") ?? "";
        if (!Regex.IsMatch(database, @"\AClinicManagement_Survey_[0-9a-f]{32}\z"))
            throw new InvalidOperationException("Run the survey launcher to obtain a dedicated database name.");
        var connection = new SqlConnectionStringBuilder(Environment.GetEnvironmentVariable("SURVEY_SQL_SERVER")
            ?? "Server=(localdb)\\MSSQLLocalDB;Integrated Security=True;TrustServerCertificate=True")
        {
            InitialCatalog = "master"
        };
        if (!string.IsNullOrEmpty(connection.AttachDBFilename))
            throw new InvalidOperationException("Use a SQL Server connection without AttachDbFilename.");
        if (args is ["--cleanup"])
        {
            await using var server = new SqlConnection(connection.ConnectionString);
            await server.OpenAsync();
            await using var command = server.CreateCommand();
            command.CommandText = $"IF DB_ID(@name) IS NOT NULL BEGIN ALTER DATABASE [{database}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{database}]; END";
            command.Parameters.AddWithValue("@name", database);
            await command.ExecuteNonQueryAsync();
            return;
        }
        connection.InitialCatalog = database;
        Environment.SetEnvironmentVariable("ConnectionStrings__ClinicManagementDb", connection.ConnectionString);
        var now = DateTime.Parse(Environment.GetEnvironmentVariable("SURVEY_NOW")
            ?? throw new InvalidOperationException("Set SURVEY_NOW via Playwright."), CultureInfo.InvariantCulture,
            DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal);
        await using var host = new SurveyHost(now);
        host.UseKestrel(options => options.Listen(IPAddress.Loopback, Port("SURVEY_API_PORT", 5260)));
        using var client = host.CreateClient();
        await using (var scope = host.Services.CreateAsyncScope())
        {
            await DevelopmentDataSeeder.SeedAsync(scope.ServiceProvider, new()
            {
                SeedDoctorSchedulesAndSlots = true,
                ScheduleDays = 14
            });
            await SurveySeed.PrepareAsync(scope.ServiceProvider);
        }
        Console.WriteLine("SURVEY_API_READY");
        await host.Services.GetRequiredService<IHostApplicationLifetime>().ApplicationStopping.WaitAsync();
    }

    private static int Port(string name, int fallback) =>
        int.TryParse(Environment.GetEnvironmentVariable(name), out var port) ? port : fallback;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureLogging(logging => logging.ClearProviders().AddSimpleConsole()
            .AddFilter("Microsoft", LogLevel.Warning).SetMinimumLevel(LogLevel.Warning));
        builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(
            new Dictionary<string, string?>
            {
                ["AllowedOrigins:0"] = "http://127.0.0.1:" + Port("SURVEY_WEB_PORT", 5175),
                ["AiProvider:IsEnabled"] = "false",
                ["Rag:IsEnabled"] = "false"
            }));
        builder.ConfigureTestServices(services =>
        {
            services.AddDataProtection().UseEphemeralDataProtectionProvider();
            services.RemoveAll<IDateTimeProvider>();
            services.AddSingleton<IDateTimeProvider>(new SurveyClock(utcNow));
        });
    }
}

internal sealed class SurveyClock(DateTime utc) : IDateTimeProvider
{
    private readonly DateTimeProvider converter = new();
    public DateTime UtcNow => utc;
    public DateTime VietnamNow => ConvertUtcToVietnam(utc);
    public DateOnly VietnamToday => DateOnly.FromDateTime(VietnamNow);
    public TimeOnly VietnamTime => TimeOnly.FromDateTime(VietnamNow);
    public TimeZoneInfo VietnamTimeZone => converter.VietnamTimeZone;
    public DateTime ConvertUtcToVietnam(DateTime value) => converter.ConvertUtcToVietnam(value);
    public DateTime ConvertVietnamToUtc(DateTime value) => converter.ConvertVietnamToUtc(value);
}

internal static class SurveyLifetime
{
    public static async Task WaitAsync(this CancellationToken stopping)
    {
        try { await Task.Delay(Timeout.InfiniteTimeSpan, stopping); }
        catch (OperationCanceledException) when (stopping.IsCancellationRequested) { }
    }
}
