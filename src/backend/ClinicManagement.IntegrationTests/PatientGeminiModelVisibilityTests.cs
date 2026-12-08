using System.Collections.Concurrent;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ClinicManagement.Application.AI;
using ClinicManagement.Infrastructure.AI;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Xunit;

namespace ClinicManagement.IntegrationTests;

public sealed class PatientGeminiModelVisibilityTests(CustomWebApplicationFactory factory) : IntegrationTestBase(factory)
{
    private const string FakeKey = "AQ.model-visibility-key-not-real-000000000000000000";

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Blank_or_missing_model_name_uses_the_code_default_for_patient_chat(string? configured)
    {
        var settings = new Dictionary<string, string?> { ["AiProvider:IsEnabled"] = "true" };
        if (configured is not null)
            settings["AiProvider:ModelName"] = configured;
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        var options = Bind(configuration);

        var snapshot = new AiProviderConfigurationInspector(configuration, Options.Create(options)).GetSnapshot();

        Assert.Equal("gemini-4-hydrogen", snapshot.PatientModelName);
        Assert.Equal("AiProviderOptions default", snapshot.PatientModelSource);
    }

    [Fact]
    public void Configured_model_name_is_used_and_its_configuration_source_is_reported()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["AiProvider:ModelName"] = " gemini-configured-model " })
            .Build();
        var options = Bind(configuration);

        var snapshot = new AiProviderConfigurationInspector(configuration, Options.Create(options)).GetSnapshot();

        Assert.Equal("gemini-configured-model", snapshot.PatientModelName);
        Assert.Contains("MemoryConfigurationProvider", snapshot.PatientModelSource);
    }

    [Fact]
    public void Startup_logs_the_default_patient_model_once_without_the_key()
    {
        var logs = new CapturingLoggerProvider();
        using var host = CreateHost(logs, new() { ["AiProvider:IsEnabled"] = "true", ["GEMINI_API_KEY"] = FakeKey });
        _ = host.Services;

        var line = Assert.Single(logs.Entries, entry => entry.Message.StartsWith("Patient AI provider", StringComparison.Ordinal));
        Assert.Equal(LogLevel.Information, line.Level);
        Assert.Contains("gemini-4-hydrogen", line.Message);
        Assert.Contains("source: AiProviderOptions default", line.Message);
        Assert.DoesNotContain(logs.Entries, entry => entry.Message.Contains(FakeKey, StringComparison.Ordinal));
    }

    [Fact]
    public void Startup_logs_a_configured_patient_model_with_its_source()
    {
        var logs = new CapturingLoggerProvider();
        using var host = CreateHost(logs, new()
        {
            ["AiProvider:IsEnabled"] = "true",
            ["AiProvider:ModelName"] = "gemini-configured-model",
            ["GEMINI_API_KEY"] = FakeKey
        });
        _ = host.Services;

        var line = Assert.Single(logs.Entries, entry => entry.Message.StartsWith("Patient AI provider", StringComparison.Ordinal));
        Assert.Contains("gemini-configured-model", line.Message);
        Assert.Contains("MemoryConfigurationProvider", line.Message);
        Assert.DoesNotContain(logs.Entries, entry => entry.Message.Contains(FakeKey, StringComparison.Ordinal));
    }

    [Fact]
    public void Startup_does_not_log_a_patient_model_when_the_provider_is_off()
    {
        var logs = new CapturingLoggerProvider();
        using var host = CreateHost(logs, new() { ["AiProvider:IsEnabled"] = "false", ["GEMINI_API_KEY"] = FakeKey });
        _ = host.Services;

        Assert.DoesNotContain(logs.Entries, entry => entry.Message.StartsWith("Patient AI provider", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(null, "gemini-4-hydrogen")]
    [InlineData("gemini-configured-model", "gemini-configured-model")]
    public async Task Admin_health_card_shows_the_patient_model_but_never_the_key(string? configured, string expected)
    {
        var settings = new Dictionary<string, string?> { ["AiProvider:IsEnabled"] = "false", ["GEMINI_API_KEY"] = FakeKey };
        if (configured is not null)
            settings["AiProvider:ModelName"] = configured;
        using var host = CreateHost(new CapturingLoggerProvider(), settings);
        var admin = host.CreateClient();
        var login = await admin.PostAsJsonAsync("/api/v1/auth/login", new { emailOrPhone = "admin@test.com", password = "Pass@123" });
        using (var loginDocument = JsonDocument.Parse(await login.Content.ReadAsStringAsync()))
            admin.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
                "Bearer", loginDocument.RootElement.GetProperty("data").GetProperty("accessToken").GetString());

        var response = await admin.PostAsJsonAsync("/api/v1/ai/copilot/chat", new { message = "Xem tình trạng AI" });
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, body);

        using var document = JsonDocument.Parse(body);
        var card = Assert.Single(document.RootElement.GetProperty("data").GetProperty("cards").EnumerateArray(),
            item => item.GetProperty("type").GetString() == "admin_ai_health");
        var data = card.GetProperty("data");
        Assert.Equal(expected, data.GetProperty("patientModelName").GetString());
        Assert.False(string.IsNullOrWhiteSpace(data.GetProperty("patientModelSource").GetString()));
        Assert.True(data.GetProperty("keyConfigured").GetBoolean());
        Assert.DoesNotContain(FakeKey, body, StringComparison.Ordinal);
        Assert.Equal(expected, host.Services.GetRequiredService<IAiProviderConfigurationInspector>().GetSnapshot().PatientModelName);
    }

    private static AiProviderOptions Bind(IConfiguration configuration)
    {
        var options = configuration.GetSection(AiProviderOptions.SectionName).Get<AiProviderOptions>()!;
        options.ApplyConfiguredModelName(configuration["AiProvider:ModelName"]);
        return options;
    }

    private WebApplicationFactory<Program> CreateHost(CapturingLoggerProvider logs, Dictionary<string, string?> settings) =>
        Factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(settings));
            builder.ConfigureLogging(logging => logging.AddProvider(logs).AddFilter<CapturingLoggerProvider>(null, LogLevel.Trace));
        });

    private sealed record LogEntry(string Category, LogLevel Level, string Message);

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
                => entries.Enqueue(new LogEntry(category, logLevel, formatter(state, exception)));
        }
    }
}
