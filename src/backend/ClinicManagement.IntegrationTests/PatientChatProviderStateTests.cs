using System.Net.Http.Json;
using ClinicManagement.Application.AI;
using ClinicManagement.Application.AI.DTOs;
using ClinicManagement.Application.Common.Models;
using Moq;

namespace ClinicManagement.IntegrationTests;

[Collection(AiPhase12AcceptanceCollection.Name)]
public sealed class PatientChatProviderStateTests(CustomWebApplicationFactory factory) : IntegrationTestBase(factory)
{
    [Theory]
    [InlineData("Disabled", "Disabled", false)]
    [InlineData("Timeout", "Degraded", true)]
    public async Task Relative_doctor_pick_warns_only_when_the_provider_really_failed(string providerStatus, string state, bool called)
    {
        await AuthenticateAsync("pat1@test.com");
        Factory.MockAiProvider.Setup(provider => provider.ChatWithAiAsync(It.IsAny<string>(), It.IsAny<List<ChatMessageDto>>(),
                It.IsAny<List<WhitelistItemDto>>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AiChatProviderResult { IsSuccess = false, Status = providerStatus });
        using var http = await Client.PostAsJsonAsync("/api/v1/ai/chat", new AiChatRequestDto
        {
            Message = "Tôi chọn người thứ hai", PendingSpecialtyId = SpecialtyEntityId, DisplayedDoctorIds = [DoctorEntityId, Doctor2EntityId]
        });
        http.EnsureSuccessStatusCode();
        var response = (await http.Content.ReadFromJsonAsync<ApiResponse<AiChatResponseDto>>())!.Data!;

        Assert.Equal(state, response.ProviderState);
        Assert.Equal(called, response.ProviderWasCalled);
        Assert.Equal(AiProviderStatusContract.ExecutionDeterministicFallback, response.ExecutionMode);
    }
}
