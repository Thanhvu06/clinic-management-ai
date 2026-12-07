using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ClinicManagement.Api;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

namespace ClinicManagement.IntegrationTests;

[Collection(AiPhase12AcceptanceCollection.Name)]
public sealed class AiChatRateLimitBudgetTests(CustomWebApplicationFactory factory) : IntegrationTestBase(factory)
{
    [Fact]
    public void Shipped_settings_allow_30_chats_and_40_ai_calls_per_minute()
    {
        var configuration = new ConfigurationBuilder()
            .SetBasePath(AppContext.BaseDirectory)
            .AddJsonFile("appsettings.json", optional: false)
            .Build();

        var options = configuration.GetSection(AiRateLimitOptions.SectionName).Get<AiRateLimitOptions>()!;

        Assert.Equal(60, options.WindowSeconds);
        Assert.Equal(30, options.ChatPermitLimit);
        Assert.Equal(40, options.EndpointPermitLimit);
        Assert.Equal(30, new AiRateLimitOptions().ChatPermitLimit);
        Assert.Equal(40, new AiRateLimitOptions().EndpointPermitLimit);
    }

    [Fact]
    public async Task Rejected_chat_tells_the_client_how_long_to_wait()
    {
        using var host = Factory.WithWebHostBuilder(builder =>
            builder.UseSetting($"{AiRateLimitOptions.SectionName}:TestingPermitLimit", "1"));
        using var client = host.CreateClient();
        using var login = await client.PostAsJsonAsync("/api/v1/auth/login", new { emailOrPhone = "pat1@test.com", password = "Pass@123" });
        login.EnsureSuccessStatusCode();
        var token = (await login.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data").GetProperty("accessToken").GetString();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync("/api/v1/ai/chat", new { message = "Xin chào" })).StatusCode);
        using var rejected = await client.PostAsJsonAsync("/api/v1/ai/chat", new { message = "tôi bị đau đầu" });

        Assert.Equal(HttpStatusCode.TooManyRequests, rejected.StatusCode);
        var header = Assert.Single(rejected.Headers.GetValues("Retry-After"));
        var body = await rejected.Content.ReadFromJsonAsync<JsonElement>();
        var seconds = body.GetProperty("retryAfterSeconds").GetInt32();
        Assert.InRange(seconds, 1, 60);
        Assert.Equal(seconds.ToString(), header);
        Assert.Equal("TOO_MANY_REQUESTS", body.GetProperty("errorCode").GetString());
        Assert.Contains($"{seconds} giây", body.GetProperty("message").GetString());
    }
}
