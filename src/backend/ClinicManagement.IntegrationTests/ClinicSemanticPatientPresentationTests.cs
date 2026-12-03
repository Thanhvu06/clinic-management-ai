using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ClinicManagement.Application.AI.DTOs;
using ClinicManagement.Application.Common.Models;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;

namespace ClinicManagement.IntegrationTests;

public sealed class ClinicSemanticPatientPresentationTests(CustomWebApplicationFactory factory) : IntegrationTestBase(factory)
{
    [Theory]
    [InlineData("Xem hóa đơn chưa thanh toán của tôi", "Quầy còn hóa đơn nào chưa thanh toán?")]
    [InlineData("Cho mình xem biên lai chờ thanh toán", "Cho xem biên lai chờ thanh toán")]
    [InlineData("hoa don chua thanh toan cua minh", "biên lai nào khách chưa trả?")]
    [InlineData("Hóa đơn nào của tôi chưa thanh toán?", "Danh sách hóa đơn chưa thanh toán")]
    [InlineData("Tôi còn biên lai nào chờ thanh toán không?", "Có biên lai nào đang chờ thanh toán không?")]
    [InlineData("cho toi xem vien phi chua thanh toan", "hoa don chua thanh toan")]
    public async Task Empty_unpaid_bills_have_natural_replies_for_both_roles(string patientQuestion, string receptionQuestion)
    {
        using var patient = await CreateAuthenticatedClientAsync("pat1@test.com");
        using var patientResponse = await patient.PostAsJsonAsync("/api/v1/ai/chat", new AiChatRequestDto { Message = patientQuestion });
        patientResponse.EnsureSuccessStatusCode();
        var answer = (await patientResponse.Content.ReadFromJsonAsync<ApiResponse<AiChatResponseDto>>())!.Data!;
        Assert.Equal("Bạn không còn hóa đơn nào chưa thanh toán.", answer.Message);

        using var reception = await CreateAuthenticatedClientAsync("rec@test.com");
        using var receptionResponse = await reception.PostAsJsonAsync("/api/v1/ai/copilot/chat", new AiCopilotRequestDto { Message = receptionQuestion });
        receptionResponse.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await receptionResponse.Content.ReadAsStringAsync());
        var message = document.RootElement.GetProperty("data").GetProperty("message").GetString();
        Assert.Equal("Hiện không còn hóa đơn nào chưa thanh toán.", message?.Trim());
    }
}

public sealed class ClinicSemanticRateLimitTests(ClinicSemanticRateLimitFactory factory)
    : IntegrationTestBase(factory), IClassFixture<ClinicSemanticRateLimitFactory>
{
    [Fact]
    public async Task Patient_chat_limit_returns_429_without_claiming_a_draft_for_distinct_questions()
    {
        using var patient = await CreateAuthenticatedClientAsync("pat1@test.com");
        using var initial = await patient.PostAsJsonAsync("/api/v1/ai/chat", new AiChatRequestDto { Message = "Chào trợ lý" });
        Assert.True(initial.IsSuccessStatusCode, await initial.Content.ReadAsStringAsync());

        foreach (var question in new[] { "Phòng khám mở cửa lúc nào?", "Cho tôi xem hóa đơn đã phát hành", "Tôi muốn xem lịch khám của mình",
                     "Thứ bảy phòng khám làm việc không?", "Cho tôi xem đơn thuốc của mình", "Tôi cần xem kết quả xét nghiệm" })
        {
            using var response = await patient.PostAsJsonAsync("/api/v1/ai/chat", new AiChatRequestDto { Message = question });
            Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var error = json.RootElement;
            Assert.DoesNotContain("bản nháp", error.GetRawText(), StringComparison.OrdinalIgnoreCase);
            Assert.False(error.TryGetProperty("bookingDraft", out _));
        }
    }
}

public sealed class ClinicSemanticRateLimitFactory : CustomWebApplicationFactory
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("AiRateLimiting:TestingPermitLimit", "1");
        builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(
            new Dictionary<string, string?> { ["AiRateLimiting:TestingPermitLimit"] = "1" }));
    }
}
