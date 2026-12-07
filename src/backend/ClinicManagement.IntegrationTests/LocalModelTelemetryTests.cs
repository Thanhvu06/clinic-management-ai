using ClinicManagement.Application.AI;
using ClinicManagement.Application.AI.Knowledge;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace ClinicManagement.IntegrationTests;

[Collection(AiPhase12AcceptanceCollection.Name)]
public sealed class LocalModelTelemetryTests(CustomWebApplicationFactory factory) : IntegrationTestBase(factory)
{
    private const string FastingQuestion = "trước khi lấy máu xét nghiệm có cần nhịn ăn không";

    [Fact]
    public async Task Local_llm_answer_with_gemini_off_is_not_reported_as_a_provider_call()
    {
        using var transport = new PatientGeminiTestTransport();
        using var host = WithLocalAnswer(PatientGeminiProviderTests.CreateHost(Factory, transport, enabled: false, hasKey: true), generated: true);
        using var patient = await PatientGeminiProviderTests.LoginAsync(host);

        var response = await PatientGeminiProviderTests.ChatAsync(patient, FastingQuestion);

        Assert.Equal("KnowledgeAnswer", response.DialogueOutcome);
        Assert.False(response.ProviderWasCalled);
        Assert.Equal(0, response.ProviderAttemptCount);
        Assert.Equal(AiProviderStatusContract.ExecutionLocalModelAssisted, response.ExecutionMode);
        Assert.Equal(AiProviderStatusContract.Disabled, response.ProviderStatus);
        Assert.Equal(AiProviderStatusContract.LocalModelSuccess, response.LocalModelStatus);
        Assert.Equal(AiProviderStatusContract.LocalModel, response.ProviderState);
        Assert.False(response.FallbackActive);
        Assert.Empty(transport.Requests);
    }

    [Fact]
    public async Task Local_llm_answer_with_gemini_on_reports_gemini_as_not_called()
    {
        using var transport = new PatientGeminiTestTransport();
        using var host = WithLocalAnswer(PatientGeminiProviderTests.CreateHost(Factory, transport, enabled: true, hasKey: true), generated: true);
        using var patient = await PatientGeminiProviderTests.LoginAsync(host);

        var response = await PatientGeminiProviderTests.ChatAsync(patient, FastingQuestion);

        Assert.False(response.ProviderWasCalled);
        Assert.Equal(AiProviderStatusContract.ExecutionLocalModelAssisted, response.ExecutionMode);
        Assert.Equal(AiProviderStatusContract.NotCalled, response.ProviderStatus);
        Assert.Equal(AiProviderStatusContract.LocalModelSuccess, response.LocalModelStatus);
        Assert.Equal(AiProviderStatusContract.LocalModel, response.ProviderState);
        Assert.Empty(transport.Requests);
    }

    [Fact]
    public async Task Failed_local_llm_falls_back_to_extract_without_claiming_a_provider_call()
    {
        using var transport = new PatientGeminiTestTransport();
        using var host = WithLocalAnswer(PatientGeminiProviderTests.CreateHost(Factory, transport, enabled: false, hasKey: true), generated: false);
        using var patient = await PatientGeminiProviderTests.LoginAsync(host);

        var response = await PatientGeminiProviderTests.ChatAsync(patient, FastingQuestion);

        Assert.Equal("KnowledgeExtractive", response.DialogueOutcome);
        Assert.False(response.ProviderWasCalled);
        Assert.Equal(AiProviderStatusContract.ExecutionDeterministicFallback, response.ExecutionMode);
        Assert.Equal(AiProviderStatusContract.Disabled, response.ProviderStatus);
        Assert.Equal(AiProviderStatusContract.LocalModelFailed, response.LocalModelStatus);
        Assert.Equal(AiProviderStatusContract.Degraded, response.ProviderState);
    }

    [Fact]
    public async Task Local_llm_booking_policy_answer_is_not_reported_as_a_provider_call()
    {
        using var transport = new PatientGeminiTestTransport();
        using var host = WithLocalAnswer(PatientGeminiProviderTests.CreateHost(Factory, transport, enabled: false, hasKey: true), generated: true);
        using var patient = await PatientGeminiProviderTests.LoginAsync(host);

        var response = await PatientGeminiProviderTests.ChatAsync(patient, "Quy định đặt lịch khám của phòng khám là gì?");

        Assert.Equal("prepare-tests", Assert.Single(response.Sources).DocId);
        Assert.False(response.ProviderWasCalled);
        Assert.Equal(0, response.ProviderAttemptCount);
        Assert.Equal(AiProviderStatusContract.Disabled, response.ProviderStatus);
        Assert.Equal(AiProviderStatusContract.LocalModelSuccess, response.LocalModelStatus);
        Assert.Empty(transport.Requests);
    }

    [Fact]
    public async Task Gemini_answer_still_reports_provider_assistance()
    {
        using var transport = new PatientGeminiTestTransport();
        using var host = PatientGeminiProviderTests.CreateHost(Factory, transport, enabled: true, hasKey: true);
        using var patient = await PatientGeminiProviderTests.LoginAsync(host);

        var response = await PatientGeminiProviderTests.ChatAsync(patient, "Chào bác sĩ nhé");

        Assert.True(response.ProviderWasCalled);
        Assert.Equal(AiProviderStatusContract.ExecutionProviderAssisted, response.ExecutionMode);
        Assert.Equal(AiProviderStatusContract.Online, response.ProviderState);
        Assert.Equal(AiProviderStatusContract.LocalModelNotCalled, response.LocalModelStatus);
        Assert.Single(transport.Requests);
    }

    [Fact]
    public async Task Gemini_failure_keeps_the_g1b_fallback()
    {
        using var transport = new PatientGeminiTestTransport("Timeout");
        using var host = PatientGeminiProviderTests.CreateHost(Factory, transport, enabled: true, hasKey: true);
        using var patient = await PatientGeminiProviderTests.LoginAsync(host);

        var response = await PatientGeminiProviderTests.ChatAsync(patient, "Chào bác sĩ nhé");

        Assert.True(response.ProviderWasCalled);
        Assert.Equal("Timeout", response.ProviderStatus);
        Assert.Equal(AiProviderStatusContract.Degraded, response.ProviderState);
        Assert.Equal(AiProviderStatusContract.ExecutionDeterministicFallback, response.ExecutionMode);
        Assert.Equal(AiProviderStatusContract.LocalModelNotCalled, response.LocalModelStatus);
    }

    [Fact]
    public async Task Rule_answer_keeps_its_deterministic_telemetry()
    {
        using var transport = new PatientGeminiTestTransport();
        using var host = PatientGeminiProviderTests.CreateHost(Factory, transport, enabled: false, hasKey: true);
        using var patient = await PatientGeminiProviderTests.LoginAsync(host);

        var response = await PatientGeminiProviderTests.ChatAsync(patient, "Phòng khám có giờ làm việc thế nào?");

        Assert.Equal("FacilityInquiryResolved", response.DialogueOutcome);
        Assert.False(response.ProviderWasCalled);
        Assert.Equal(AiProviderStatusContract.ExecutionDeterministicFallback, response.ExecutionMode);
        Assert.Equal(AiProviderStatusContract.NotCalled, response.ProviderStatus);
        Assert.Equal(AiProviderStatusContract.LocalModelNotCalled, response.LocalModelStatus);
    }

    private static WebApplicationFactory<Program> WithLocalAnswer(WebApplicationFactory<Program> host, bool generated) =>
        host.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IClinicKnowledgeAnswerer>();
            services.AddSingleton<IClinicKnowledgeAnswerer>(new FixedAnswerer(generated));
        }));

    private sealed class FixedAnswerer(bool generated) : IClinicKnowledgeAnswerer
    {
        public Task<KnowledgeAnswer?> AnswerAsync(string question, CancellationToken ct = default) =>
            Task.FromResult<KnowledgeAnswer?>(new KnowledgeAnswer(
                "Nên nhịn ăn 8 tiếng trước khi lấy máu xét nghiệm đường huyết.",
                [new KnowledgeSource("prepare-tests", "Chuẩn bị xét nghiệm", "Nhịn ăn")], generated, true));
    }
}
