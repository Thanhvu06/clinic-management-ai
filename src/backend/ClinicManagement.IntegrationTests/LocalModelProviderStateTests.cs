using ClinicManagement.Application.AI;
using ClinicManagement.Application.AI.Knowledge;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace ClinicManagement.IntegrationTests;

[Collection(AiPhase12AcceptanceCollection.Name)]
public sealed class LocalModelProviderStateTests(CustomWebApplicationFactory factory) : IntegrationTestBase(factory)
{
    private const string FastingQuestion = "trước khi lấy máu xét nghiệm có cần nhịn ăn không";

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Local_llm_knowledge_answer_is_labelled_local_not_online(bool geminiEnabled)
    {
        using var transport = new PatientGeminiTestTransport();
        using var host = WithLocalAnswer(PatientGeminiProviderTests.CreateHost(Factory, transport, geminiEnabled, hasKey: true), generated: true);
        using var patient = await PatientGeminiProviderTests.LoginAsync(host);

        var response = await PatientGeminiProviderTests.ChatAsync(patient, FastingQuestion);

        Assert.Equal("KnowledgeAnswer", response.DialogueOutcome);
        Assert.Equal(AiProviderStatusContract.LocalModel, response.ProviderState);
        Assert.NotEqual(AiProviderStatusContract.Online, response.ProviderState);
        Assert.Empty(transport.Requests);
    }

    [Fact]
    public async Task Extractive_knowledge_answer_keeps_its_existing_state()
    {
        using var transport = new PatientGeminiTestTransport();
        using var host = WithLocalAnswer(PatientGeminiProviderTests.CreateHost(Factory, transport, enabled: false, hasKey: true), generated: false);
        using var patient = await PatientGeminiProviderTests.LoginAsync(host);

        var response = await PatientGeminiProviderTests.ChatAsync(patient, FastingQuestion);

        Assert.Equal("KnowledgeExtractive", response.DialogueOutcome);
        Assert.Equal(AiProviderStatusContract.Degraded, response.ProviderState);
        Assert.Equal(AiProviderStatusContract.ExecutionDeterministicFallback, response.ExecutionMode);
    }

    [Fact]
    public async Task Gemini_called_and_answering_is_still_online()
    {
        using var transport = new PatientGeminiTestTransport();
        using var host = PatientGeminiProviderTests.CreateHost(Factory, transport, enabled: true, hasKey: true);
        using var patient = await PatientGeminiProviderTests.LoginAsync(host);

        var response = await PatientGeminiProviderTests.ChatAsync(patient, "Chào bác sĩ nhé");

        Assert.Equal(AiProviderStatusContract.Online, response.ProviderState);
        Assert.True(response.ProviderWasCalled);
        Assert.Single(transport.Requests);
    }

    [Theory]
    [InlineData("Timeout")]
    [InlineData("ServerError")]
    public async Task Gemini_failure_keeps_the_existing_degraded_fallback(string failure)
    {
        using var transport = new PatientGeminiTestTransport(failure);
        using var host = PatientGeminiProviderTests.CreateHost(Factory, transport, enabled: true, hasKey: true);
        using var patient = await PatientGeminiProviderTests.LoginAsync(host);

        var response = await PatientGeminiProviderTests.ChatAsync(patient, "Chào bác sĩ nhé");

        Assert.Equal(AiProviderStatusContract.Degraded, response.ProviderState);
        Assert.Equal(AiProviderStatusContract.ExecutionDeterministicFallback, response.ExecutionMode);
        Assert.True(response.FallbackActive);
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
