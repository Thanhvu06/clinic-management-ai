using ClinicManagement.Application.AI;
using ClinicManagement.Application.AI.Interfaces;
using ClinicManagement.Infrastructure.AI;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Xunit;

namespace ClinicManagement.IntegrationTests;

public sealed class GeminiExplicitToggleTests(CustomWebApplicationFactory factory) : IntegrationTestBase(factory)
{
    private const string FakeKey = "AQ.toggle-test-key-not-real-0000000000000000000000";

    [Fact]
    public async Task A_machine_key_alone_never_turns_the_provider_on()
    {
        using var transport = new PatientGeminiTestTransport();
        using var host = CreateHost(transport, new() { ["GEMINI_API_KEY"] = FakeKey });

        var options = host.Services.GetRequiredService<IOptions<AiProviderOptions>>().Value;
        Assert.False(options.IsEnabled);
        using var patient = await PatientGeminiProviderTests.LoginAsync(host);
        var answer = await PatientGeminiProviderTests.ChatAsync(patient, "Tôi bị đau bụng âm ỉ sau ăn");

        Assert.Equal("Disabled", answer.ProviderStatus);
        Assert.False(answer.ProviderWasCalled);
        Assert.Empty(transport.Requests);
    }

    [Theory]
    [InlineData("false", FakeKey, false)]
    [InlineData("true", "", false)]
    [InlineData("true", FakeKey, true)]
    public void Provider_is_on_only_when_explicitly_enabled_and_a_key_is_present(string isEnabled, string key, bool expected)
    {
        using var transport = new PatientGeminiTestTransport();
        using var host = CreateHost(transport, new() { ["AiProvider:IsEnabled"] = isEnabled, ["GEMINI_API_KEY"] = key });

        var options = host.Services.GetRequiredService<IOptions<AiProviderOptions>>().Value;
        Assert.Equal(expected, options.IsEnabled);
        Assert.Equal(key.Length > 0, host.Services.GetRequiredService<IAiProviderConfigurationInspector>().GetSnapshot().KeyConfigured);
    }

    private WebApplicationFactory<Program> CreateHost(PatientGeminiTestTransport transport, Dictionary<string, string?> settings) =>
        Factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(settings));
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IAiSpecialtySuggestionProvider>();
                services.AddHttpClient<IAiSpecialtySuggestionProvider, PatientGeminiAiProvider>()
                    .ConfigurePrimaryHttpMessageHandler(() => transport);
            });
        });
}
