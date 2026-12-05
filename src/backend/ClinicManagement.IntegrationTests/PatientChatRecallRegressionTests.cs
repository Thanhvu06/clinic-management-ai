using System.Net.Http.Json;
using ClinicManagement.Application.AI.DTOs;
using ClinicManagement.Application.Common.Models;

namespace ClinicManagement.IntegrationTests;

[Collection(AiPhase12AcceptanceCollection.Name)]
public sealed class PatientChatRecallRegressionTests(CustomWebApplicationFactory factory) : IntegrationTestBase(factory)
{
    [Theory]
    [InlineData("Gối phải nhức khi đi bộ xuống dốc mấy hôm nay", "SP07")]
    [InlineData("Mẹ tôi nhức quanh gối lúc gập chân", "SP07")]
    [InlineData("co tay trai dau khi xoay nap chai", "SP07")]
    [InlineData("Giọng em vẫn khàn sau mấy ngày nói chuyện", "SP05")]
    [InlineData("Ba tôi đi cầu thường ra phân lỏng", "SP11")]
    [InlineData("Tôi dùng máy đo đường ở nhà thấy số cao", "SP09")]
    public async Task Ordinary_symptom_variants_offer_the_expected_specialty_without_ollama(string text, string specialty)
    {
        using var patient = await CreateAuthenticatedClientAsync("pat1@test.com");

        var reply = await ChatAsync(patient, text);

        Assert.Equal(specialty, reply.SpecialtySuggestions.First().SpecialtyCode);
        Assert.Equal("SymptomRuleResolved", reply.DialogueOutcome);
        Assert.False(reply.ProviderWasCalled);
        Assert.Contains(reply.Actions, action => action.Type == AiActionTypes.StartBooking && action.Payload?.SpecialtyCode == specialty);
    }

    [Fact]
    public async Task A_pricing_reference_applies_only_to_a_visible_conversation_turn()
    {
        using var patient = await CreateAuthenticatedClientAsync("pat1@test.com");
        var session = $"sess_{Guid.NewGuid():N}";
        const string anchor = "Phí khám da liễu bao nhiêu tiền?";
        await ChatAsync(patient, anchor, session);

        const string question = "Mức thu cho một lần khám khoa bạn vừa gợi ý là bao nhiêu?";
        var unanchored = await ChatAsync(patient, question, $"sess_{Guid.NewGuid():N}");
        var anchored = await ChatAsync(patient, question, session, anchor);

        Assert.DoesNotContain("Chi phí khám chuyên khoa **Da liễu**", unanchored.Message);
        Assert.Equal("PricingInquiryResolved", anchored.DialogueOutcome);
        Assert.Contains("Chi phí khám chuyên khoa **Da liễu**", anchored.Message);
    }

    [Theory]
    [InlineData("Mở giúp chứng từ thu phí của tôi", "patient.get_my_bills")]
    [InlineData("Mở phiếu cận lâm sàng đã cấp cho mình", "patient.get_my_diagnostic_results")]
    [InlineData("Mở phiếu kê toa điện tử của em", "patient.get_my_prescriptions")]
    public async Task Record_aliases_use_existing_own_data_tools(string text, string tool)
    {
        using var patient = await CreateAuthenticatedClientAsync("pat1@test.com");

        var reply = await ChatAsync(patient, text);

        Assert.Contains(reply.ToolResults, result => result.ToolName == tool);
        Assert.Empty(reply.SpecialtySuggestions);
    }

    [Fact]
    public async Task No_show_policy_takes_priority_over_a_new_symptom_and_a_location_question()
    {
        using var patient = await CreateAuthenticatedClientAsync("pat1@test.com");

        var reply = await ChatAsync(patient, "Gối bên phải nhức, khám ở đâu nếu tôi đang bị khóa đặt lịch do vắng mặt?");

        Assert.Equal("KnowledgeExtractive", reply.DialogueOutcome);
        Assert.Contains("vắng mặt", reply.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(reply.SpecialtySuggestions);
    }

    private static async Task<AiChatResponseDto> ChatAsync(HttpClient patient, string message, string? session = null, string? previous = null)
    {
        using var response = await patient.PostAsJsonAsync("/api/v1/ai/chat", new AiChatRequestDto
        {
            Message = message, SessionId = session,
            Context = previous is null ? [] : [new() { Role = "user", Content = previous }]
        });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<ApiResponse<AiChatResponseDto>>())!.Data!;
    }
}
