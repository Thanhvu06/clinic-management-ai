using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using ClinicManagement.Api.Authentication;
using ClinicManagement.Infrastructure.Identity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace ClinicManagement.IntegrationTests;

public class SessionStampAbortLoggingTests(CustomWebApplicationFactory factory) : IntegrationTestBase(factory)
{
    private const string AbortHeader = "X-Test-Abort-Before-Auth";

    [Fact]
    public async Task Client_abort_during_session_stamp_check_logs_nothing_at_error_level()
    {
        var logs = new CapturingLoggerProvider();
        using var app = Factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureLogging(logging => logging.AddProvider(logs).AddFilter<CapturingLoggerProvider>(null, LogLevel.Trace));
            builder.ConfigureServices(services => services.AddSingleton<IStartupFilter, AbortRequestStartupFilter>());
        });
        using var client = app.CreateClient();
        var token = await LoginTokenAsync(client, "rec@test.com");

        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/auth/me");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.Add(AbortHeader, "1");
        await client.SendAsync(request);

        var errors = logs.Entries.Where(e => e.Level >= LogLevel.Error).Select(e => $"{e.Category}: {e.Message} {e.Exception}").ToList();
        Assert.True(errors.Count == 0, string.Join("\n", errors));
        Assert.Contains(logs.Entries, e => e.Category == SessionStampTokenValidation.LoggerCategory && e.Level == LogLevel.Debug);
    }

    [Fact]
    public async Task Rotated_session_stamp_still_returns_401()
    {
        using var client = Factory.CreateClient();
        var token = await LoginTokenAsync(client, "pharm@test.com");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/auth/me")).StatusCode);

        using (var scope = Factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = await users.FindByEmailAsync("pharm@test.com");
            await users.UpdateSecurityStampAsync(user!);
        }

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/auth/me")).StatusCode);
    }

    private static async Task<string> LoginTokenAsync(HttpClient client, string email)
    {
        var response = await client.PostAsJsonAsync("/api/v1/auth/login", new { emailOrPhone = email, password = "Pass@123" });
        using var doc = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return doc.RootElement.GetProperty("data").GetProperty("accessToken").GetString()!;
    }

    // TestServer cannot reliably cancel at the exact moment of the stamp query, so the token is cancelled up front.
    private sealed class AbortRequestStartupFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use(async (context, nextMiddleware) =>
            {
                if (context.Request.Headers.ContainsKey(AbortHeader))
                    context.RequestAborted = new CancellationToken(canceled: true);
                await nextMiddleware(context);
            });
            next(app);
        };
    }

    private sealed record LogEntry(string Category, LogLevel Level, string Message, string? Exception);

    private sealed class CapturingLoggerProvider : ILoggerProvider
    {
        public ConcurrentQueue<LogEntry> Entries { get; } = new();

        public ILogger CreateLogger(string categoryName) => new CapturingLogger(categoryName, Entries);

        public void Dispose() { }

        private sealed class CapturingLogger(string category, ConcurrentQueue<LogEntry> entries) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
                => entries.Enqueue(new LogEntry(category, logLevel, formatter(state, exception), exception?.ToString()));
        }
    }
}
