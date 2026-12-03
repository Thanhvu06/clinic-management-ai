using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ClinicManagement.Application.AI;
using ClinicManagement.Application.AI.DTOs;
using ClinicManagement.Application.AI.Interfaces;
using ClinicManagement.Application.AI.Planning;
using ClinicManagement.Application.AI.Unanswered;
using ClinicManagement.Application.Common.Interfaces;
using ClinicManagement.Domain.Entities;
using ClinicManagement.Infrastructure.AI.Unanswered;
using ClinicManagement.Infrastructure.Persistence;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using static ClinicManagement.IntegrationTests.CopilotWaveBTestData;

namespace ClinicManagement.IntegrationTests;

public sealed class AiUnansweredQuestionTests(CustomWebApplicationFactory factory) : IntegrationTestBase(factory)
{
    [Fact]
    public async Task Masks_phone_email_codes_numbers_and_known_names()
    {
        var masked = AiQuestionMasker.MaskNames(AiQuestionMasker.MaskPatterns(
            "Bệnh nhân Lê Thị Hoa, sđt 0912 345 678, email hoa.le@example.com, mã LK123 và BN 456, CCCD 079123456789 thì sao?"),
            ["Lê Thị Hoa", "An"]);
        Assert.Equal("Bệnh nhân [TÊN], sđt [SĐT], email [EMAIL], mã [MÃ] và [MÃ], CCCD [SỐ] thì sao?", masked);
        Assert.Equal("Tìm [TÊN] giúp tôi", AiQuestionMasker.MaskNames("Tìm le thi hoa giúp tôi", ["Lê Thị Hoa"]));
        Assert.Equal("Lịch hẹn ngày 26/11/2026 lúc 08:30", AiQuestionMasker.MaskPatterns("Lịch hẹn ngày 26/11/2026 lúc 08:30"));
    }

    [Fact]
    public async Task Records_unsupported_and_unclear_staff_turns_with_masked_questions_only()
    {
        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await PatientAsync(db, await FacilityAsync(db), "Đỗ Quang Vinh Kiểm Thử", "0987654321");
        }
        var reception = await CreateAuthenticatedClientAsync("rec@test.com");
        var unsupported = await ChatAsync(reception, "Chẩn đoán của bệnh nhân Đỗ Quang Vinh Kiểm Thử sđt 0987654321 mã LK1234 là gì?");
        Assert.Contains("Bạn có thể hỏi", Message(unsupported));
        Factory.MockAiProvider.Setup(x => x.PlanRoleCopilotAsync(It.IsAny<AiRolePlannerProviderRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(RolePlannerResults.Failure("Disabled", AiProviderStatusContract.FailureConfigurationDisabled));
        var doctor = await CreateAuthenticatedClientAsync("doc@test.com");
        var unclear = await ChatAsync(doctor, "zqxv blorf wombat?");
        Factory.MockAiProvider.Reset();

        using var check = Factory.Services.CreateScope();
        var rows = await check.ServiceProvider.GetRequiredService<AppDbContext>().AiUnansweredQuestions.AsNoTracking().ToListAsync();
        var staff = Assert.Single(rows, r => r.Outcome == AiUnansweredOutcomes.Unsupported && r.Role == "Receptionist");
        Assert.Equal("Chẩn đoán của bệnh nhân [TÊN] sđt [SĐT] mã [MÃ] là gì?", staff.MaskedQuestion);
        Assert.Equal(AiUnansweredChannels.StaffCopilot, staff.Channel);
        Assert.Equal("Bệnh nhân, hồ sơ", staff.IntentGroup);
        Assert.DoesNotContain(rows, r => r.MaskedQuestion.Contains("Vinh") || r.MaskedQuestion.Contains("0987654321"));
        var notUnderstood = Assert.Single(rows, r => r.MaskedQuestion == "zqxv blorf wombat?");
        Assert.Equal(AiUnansweredOutcomes.Unclear, notUnderstood.Outcome);
        Assert.Equal("Doctor", notUnderstood.Role);
        Assert.DoesNotContain(Message(unclear), rows.Select(r => r.MaskedQuestion));
    }

    [Fact]
    public async Task Records_errors_when_the_assistant_throws_and_skips_answered_turns()
    {
        var broken = new Mock<IAiRoleCopilotService>();
        broken.Setup(s => s.ChatAsync(It.IsAny<AiCopilotRequestDto>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("Lỗi giả lập"));
        using var failing = Factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddScoped(_ => broken.Object)));
        var client = failing.CreateClient();
        var login = await client.PostAsJsonAsync("/api/v1/auth/login", new { emailOrPhone = "admin@test.com", password = "Pass@123" });
        var token = JsonDocument.Parse(await login.Content.ReadAsStringAsync()).RootElement.GetProperty("data").GetProperty("accessToken").GetString();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var response = await client.PostAsJsonAsync("/api/v1/ai/copilot/chat", new { message = "Doanh thu quý lỗi giả lập liên hệ 0911222333" });
        Assert.False(response.IsSuccessStatusCode);

        var answered = await ChatAsync(await CreateAuthenticatedClientAsync("admin@test.com"), "Tổng quan tuần này");
        Assert.Contains("lịch hẹn", Message(answered));
        using var scope = Factory.Services.CreateScope();
        var rows = await scope.ServiceProvider.GetRequiredService<AppDbContext>().AiUnansweredQuestions.AsNoTracking().ToListAsync();
        var error = Assert.Single(rows, r => r.MaskedQuestion.StartsWith("Doanh thu quý lỗi giả lập", StringComparison.Ordinal));
        Assert.Equal(AiUnansweredOutcomes.Error, error.Outcome);
        Assert.Equal("Doanh thu quý lỗi giả lập liên hệ [SĐT]", error.MaskedQuestion);
        Assert.Equal("Admin", error.Role);
        Assert.DoesNotContain(rows, r => r.MaskedQuestion == "Tổng quan tuần này");
    }

    [Fact]
    public async Task Patient_chat_classifier_maps_unclear_out_of_scope_and_errors()
    {
        Assert.Equal(AiUnansweredOutcomes.Unclear, AiUnansweredClassifier.ForPatient(new AiChatResponseDto { DialogueOutcome = "UnclearInput" }));
        Assert.Equal(AiUnansweredOutcomes.Unsupported, AiUnansweredClassifier.ForPatient(new AiChatResponseDto { DialogueOutcome = "OutOfScopeMedicalRequest" }));
        Assert.Equal(AiUnansweredOutcomes.Error, AiUnansweredClassifier.ForPatient(new AiChatResponseDto { DialogueOutcome = "ToolUnavailable" }));
        Assert.Null(AiUnansweredClassifier.ForPatient(new AiChatResponseDto { DialogueOutcome = "SafetySelfHarm" }));
        Assert.Null(AiUnansweredClassifier.ForPatient(new AiChatResponseDto { DialogueOutcome = "PatientReadResolved" }));
        await Task.CompletedTask;
    }

    [Fact]
    public async Task Purges_records_older_than_ninety_days()
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var now = scope.ServiceProvider.GetRequiredService<IDateTimeProvider>().UtcNow;
        db.AiUnansweredQuestions.AddRange(Row("cau cu qua han", now.AddDays(-91)), Row("cau con han", now.AddDays(-89)));
        await db.SaveChangesAsync();
        var purged = await scope.ServiceProvider.GetRequiredService<IAiUnansweredQuestionService>().PurgeExpiredAsync();
        Assert.True(purged >= 1);
        var left = await db.AiUnansweredQuestions.AsNoTracking().Select(x => x.MaskedQuestion).ToListAsync();
        Assert.DoesNotContain("cau cu qua han", left);
        Assert.Contains("cau con han", left);
    }

    [Fact]
    public async Task Only_admin_reads_the_report_groups_similar_questions_and_exports_csv()
    {
        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var now = scope.ServiceProvider.GetRequiredService<IDateTimeProvider>().UtcNow;
            db.AiUnansweredQuestions.AddRange(
                Row("Bảng lương quarzite tháng này?", now, AiUnansweredOutcomes.Unsupported, "Doctor"),
                Row("bảng lương quarzite tháng này nhé", now.AddMinutes(-5), AiUnansweredOutcomes.Unsupported, "Receptionist"),
                Row("=quarzite lỗi", now.AddMinutes(-6), AiUnansweredOutcomes.Error, "Patient"));
            await db.SaveChangesAsync();
        }
        foreach (var email in new[] { "doc@test.com", "rec@test.com", "pat1@test.com" })
        {
            var denied = await (await CreateAuthenticatedClientAsync(email)).GetAsync("/api/v1/admin/ai-unanswered");
            Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        }
        var admin = await CreateAuthenticatedClientAsync("admin@test.com");
        var report = JsonDocument.Parse(await admin.GetStringAsync("/api/v1/admin/ai-unanswered?outcome=Unsupported")).RootElement.GetProperty("data");
        var group = report.GetProperty("groups").EnumerateArray().Single(g => g.GetProperty("question").GetString()!.Contains("quarzite"));
        Assert.Equal(2, group.GetProperty("count").GetInt32());
        Assert.Equal(["Doctor", "Receptionist"], group.GetProperty("roles").EnumerateArray().Select(r => r.GetString()));
        Assert.Equal("Bảng lương quarzite tháng này?", group.GetProperty("question").GetString());
        var patientOnly = JsonDocument.Parse(await admin.GetStringAsync("/api/v1/admin/ai-unanswered?role=Patient")).RootElement.GetProperty("data");
        Assert.All(patientOnly.GetProperty("groups").EnumerateArray(), g => Assert.Equal(["Patient"], g.GetProperty("roles").EnumerateArray().Select(r => r.GetString())));
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync("/api/v1/admin/ai-unanswered?outcome=Hacked")).StatusCode);

        var csv = await admin.GetAsync("/api/v1/admin/ai-unanswered/export");
        Assert.Equal("text/csv", csv.Content.Headers.ContentType!.MediaType);
        var bytes = await csv.Content.ReadAsByteArrayAsync();
        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, bytes[..3]);
        var text = System.Text.Encoding.UTF8.GetString(bytes[3..]);
        Assert.StartsWith("Câu hỏi (đã che),Số lần,Loại,Vai trò,Nhóm ý định,Lần gần nhất", text);
        Assert.Contains("Bảng lương quarzite tháng này?,2,Không hỗ trợ,Bác sĩ; Lễ tân,", text);
        Assert.Contains("'=quarzite lỗi,1,Lỗi,Bệnh nhân,", text);
    }

    [Fact]
    public async Task Admin_copilot_lists_top_unanswered_groups_with_a_link_to_the_page()
    {
        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var now = scope.ServiceProvider.GetRequiredService<IDateTimeProvider>().UtcNow;
            db.AiUnansweredQuestions.AddRange(
                Row("Xuất hóa đơn đỏ plumbago?", now, AiUnansweredOutcomes.Unsupported, "Receptionist"),
                Row("xuất hóa đơn đỏ plumbago", now.AddMinutes(-1), AiUnansweredOutcomes.Unsupported, "Receptionist"),
                Row("plumbago kho riêng", now.AddDays(-30), AiUnansweredOutcomes.Unclear, "Doctor"));
            await db.SaveChangesAsync();
        }
        var reply = await ChatAsync(await CreateAuthenticatedClientAsync("admin@test.com"), "Tuần này bot không trả lời được những câu nào?");
        var card = Lookup(reply);
        var rows = Rows(Table(card, "Nhóm câu hỏi gặp nhiều nhất")!.Value);
        Assert.True(rows.Any(r => r[0] == "Xuất hóa đơn đỏ plumbago?" && r[1] == "2" && r[2] == "Không hỗ trợ" && r[3] == "Lễ tân"), string.Join(" | ", rows.Select(r => string.Join(";", r))));
        Assert.DoesNotContain(rows, r => r[0] == "plumbago kho riêng");
        var action = card.GetProperty("actions")[0];
        Assert.Equal("Mở trang câu hỏi chưa trả lời được", action.GetProperty("label").GetString());
        Assert.Matches(@"^/admin/ai-unanswered\?fromDate=\d{4}-\d{2}-\d{2}&toDate=\d{4}-\d{2}-\d{2}$", action.GetProperty("route").GetString());

        var doctor = await ChatAsync(await CreateAuthenticatedClientAsync("doc@test.com"), "Tuần này bot không trả lời được những câu nào?");
        Assert.DoesNotContain("plumbago", doctor.GetRawText());
    }

    private static AiUnansweredQuestion Row(string question, DateTime at, string outcome = AiUnansweredOutcomes.Unclear, string role = "Doctor") => new()
    {
        OccurredAtUtc = at, Channel = role == "Patient" ? AiUnansweredChannels.PatientChat : AiUnansweredChannels.StaffCopilot, Role = role,
        Outcome = outcome, IntentGroup = AiUnansweredClassifier.IntentGroup(question), MaskedQuestion = question,
        Fingerprint = AiUnansweredClassifier.Fingerprint(question)
    };
}
