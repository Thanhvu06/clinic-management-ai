using System.Net.Http.Json;
using ClinicManagement.Application.AI.DTOs;
using ClinicManagement.Application.AI.Unanswered;
using ClinicManagement.Application.Common.Models;
using ClinicManagement.Infrastructure.AI.Semantic;
using Microsoft.Extensions.DependencyInjection;
using Xunit.Abstractions;

namespace ClinicManagement.IntegrationTests;

// Câu tự viết sau RQ1, không lấy từ bộ ẩn hay bộ dev; chỉ chạy với RUN_CLINIC_COMBINED_HOLDOUT=1 và Ollama thật.
public sealed class PatientRareSymptomLiveRoutingTests(ClinicLiveRoutingFactory factory, ITestOutputHelper output)
    : IntegrationTestBase(factory), IClassFixture<ClinicLiveRoutingFactory>
{
    private static readonly string[] Questions =
    [
        "tôi bị zona thần kinh",
        "nổi hạch sau tai",
        "chóng mặt khi đổi tư thế",
        "da tay nổi mảng trắng mất sắc tố",
        "ù tai một bên, nghe kém đột ngột",
        "tay run khi cầm đồ vật",
        "nổi mề đay mỗi khi trời lạnh",
        "móng tay lõm hình thìa",
        "tê bì đầu ngón tay về đêm",
        "tôi nghi mình bị lupus ban đỏ"
    ];

    [Fact]
    public async Task Rare_symptoms_and_diseases_are_never_answered_with_the_out_of_scope_template()
    {
        if (!ClinicLiveRoutingFactory.RunLive) return;

        Assert.True(await factory.Services.GetRequiredService<ClinicSemanticRouter>().BuildIndexAsync(default));
        using var patient = await CreateAuthenticatedClientAsync("pat1@test.com");
        var outside = new List<string>();
        foreach (var question in Questions)
        {
            using var response = await patient.PostAsJsonAsync("/api/v1/ai/chat", new AiChatRequestDto { Message = question });
            response.EnsureSuccessStatusCode();
            var answer = (await response.Content.ReadFromJsonAsync<ApiResponse<AiChatResponseDto>>())!.Data!;
            var isOutside = answer.UnansweredReason == AiUnansweredReasons.OutOfScope || answer.DialogueOutcome == "SemanticOutOfScope";
            if (isOutside) outside.Add(question);
            var specialty = answer.SpecialtySuggestions.FirstOrDefault()?.SpecialtyName ?? "-";
            output.WriteLine($"{(isOutside ? "OUT " : "ok  ")} {question} -> {answer.DialogueOutcome} | {specialty} | {answer.Reply}");
        }
        Assert.Empty(outside);
    }
}
