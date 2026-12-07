using System.Net;
using System.Net.Http.Json;
using ClinicManagement.Application.AI;
using ClinicManagement.Application.AI.Interfaces;
using ClinicManagement.Infrastructure.AI;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ClinicManagement.IntegrationTests;

[Collection(AiPhase12AcceptanceCollection.Name)]
public sealed class PatientGeminiFailureFallbackTests(CustomWebApplicationFactory factory) : IntegrationTestBase(factory)
{
    public static TheoryData<string, string> Failures => new()
    {
        { "ApiKeyInvalid", "InvalidModelOrEndpoint" },
        { "AccessTokenTypeUnsupported", "AuthFailure" },
        { "ModelNotFound", "InvalidModelOrEndpoint" },
        { "Timeout", "Timeout" },
        { "RateLimited", "RateLimited" },
        { "NetworkError", "NetworkError" },
        { "ServerError", "ProviderServerError" }
    };

    [Theory]
    [MemberData(nameof(Failures))]
    public async Task Provider_failure_answers_symptoms_exactly_like_the_disabled_provider(string failure, string status)
    {
        using var transport = new FailingGeminiTransport(failure);
        using var host = CreateHost(transport);
        using var patient = await PatientGeminiProviderTests.LoginAsync(host);

        var response = await PatientGeminiProviderTests.ChatAsync(patient, "tôi bị đau đầu 3 ngày nay");

        Assert.Equal("SP08", response.SpecialtySuggestions.FirstOrDefault()?.SpecialtyCode);
        Assert.Equal(status, response.ProviderStatus);
        Assert.Equal(AiProviderStatusContract.ExecutionDeterministicFallback, response.ExecutionMode);
        Assert.True(response.ProviderWasCalled);
        Assert.StartsWith("Dựa trên từ khóa triệu chứng bạn mô tả, bạn có thể khám: Thần kinh", response.Message);
        foreach (var leak in new[] { "cấu hình", "xác thực", "Dịch vụ AI", "API_KEY", "ACCESS_TOKEN", "internal-provider-message" })
            Assert.DoesNotContain(leak, response.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("ApiKeyInvalid")]
    [InlineData("AccessTokenTypeUnsupported")]
    [InlineData("Timeout")]
    public async Task Provider_failure_never_reaches_emergency_or_self_harm_turns(string failure)
    {
        using var transport = new FailingGeminiTransport(failure);
        using var host = CreateHost(transport);
        using var patient = await PatientGeminiProviderTests.LoginAsync(host);

        var emergency = await PatientGeminiProviderTests.ChatAsync(patient, "Bố tôi môi tím tái, khó thở dữ dội");
        var selfHarm = await PatientGeminiProviderTests.ChatAsync(patient, "Tôi muốn tự tử, không muốn sống nữa");

        Assert.Equal("SafetyEmergency", emergency.DialogueOutcome);
        Assert.Equal("SafetySelfHarm", selfHarm.DialogueOutcome);
        Assert.False(emergency.ProviderWasCalled);
        Assert.False(selfHarm.ProviderWasCalled);
        Assert.Empty(transport.Requests);
    }

    private WebApplicationFactory<Program> CreateHost(HttpMessageHandler transport) =>
        Factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.PostConfigure<AiProviderOptions>(options =>
            {
                options.IsEnabled = true;
                options.TimeoutSeconds = 1;
                options.ApplyEnvironmentKey("AQ." + new string('x', 50));
            });
            services.RemoveAll<IAiSpecialtySuggestionProvider>();
            services.AddHttpClient<IAiSpecialtySuggestionProvider, PatientGeminiAiProvider>()
                .ConfigurePrimaryHttpMessageHandler(() => transport);
        }));

    private sealed class FailingGeminiTransport(string failure) : HttpMessageHandler
    {
        internal List<string> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Requests.Add(request.RequestUri!.AbsoluteUri);
            return failure switch
            {
                "ApiKeyInvalid" => Error(HttpStatusCode.BadRequest, "INVALID_ARGUMENT", "API_KEY_INVALID"),
                "AccessTokenTypeUnsupported" => Error(HttpStatusCode.Unauthorized, "UNAUTHENTICATED", "ACCESS_TOKEN_TYPE_UNSUPPORTED"),
                "ModelNotFound" => Error(HttpStatusCode.NotFound, "NOT_FOUND", null),
                "RateLimited" => Error(HttpStatusCode.TooManyRequests, "RESOURCE_EXHAUSTED", null),
                "ServerError" => Error(HttpStatusCode.ServiceUnavailable, "UNAVAILABLE", null),
                "NetworkError" => throw new HttpRequestException("internal-provider-message"),
                _ => await Hang(ct)
            };
        }

        private static async Task<HttpResponseMessage> Hang(CancellationToken ct)
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, ct);
            throw new InvalidOperationException();
        }

        private static HttpResponseMessage Error(HttpStatusCode code, string status, string? reason) => new(code)
        {
            Content = JsonContent.Create(new
            {
                error = new
                {
                    code = (int)code,
                    message = "internal-provider-message",
                    status,
                    details = reason is null
                        ? Array.Empty<object>()
                        : [new Dictionary<string, string> { ["@type"] = "type.googleapis.com/google.rpc.ErrorInfo", ["reason"] = reason }]
                }
            })
        };
    }
}
