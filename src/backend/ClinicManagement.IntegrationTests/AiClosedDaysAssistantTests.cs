using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ClinicManagement.Application.AI.DTOs;
using ClinicManagement.Domain.Entities;
using ClinicManagement.Infrastructure.AI;
using ClinicManagement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ClinicManagement.IntegrationTests;

public class AiClosedDaysAssistantTests
{
    // Fixed clock: 2026-12-28 09:00 VN (Monday) -> 01/01/2027 is 4 days away!
    private static readonly DateTime FixedUtc = new(2026, 12, 28, 2, 0, 0, DateTimeKind.Utc);

    private static async Task<HttpClient> PatientClientAsync(FixedSeedWebApplicationFactory factory)
    {
        var client = factory.CreateClient();
        var login = await client.PostAsJsonAsync("/api/v1/auth/login", new { emailOrPhone = "patient@cliniccare.local", password = "Demo@12345" });
        login.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await login.Content.ReadAsStringAsync());
        var token = doc.RootElement.GetProperty("data").GetProperty("accessToken").GetString()!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private static async Task<JsonElement> AskChatAsync(HttpClient client, string message, string sessionId)
    {
        var response = await client.PostAsJsonAsync("/api/v1/ai/chat", new { message, sessionId });
        var raw = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"Chat failed: {response.StatusCode} {raw}");
        return JsonDocument.Parse(raw).RootElement.GetProperty("data").Clone();
    }

    [Theory]
    [InlineData("mùng 1 tháng 1 có làm việc không")]
    [InlineData("mung 1 thang 1 co lam viec khong")]
    [InlineData("01/01 phòng khám có mở cửa không")]
    [InlineData("1/1 phong kham mo khong")]
    [InlineData("ngày 01-01 có làm việc không")]
    [InlineData("mùng 1-1 có làm việc không")]
    [InlineData("Tết Dương lịch phòng khám có làm việc không")]
    [InlineData("tet duong lich co mo cua khong")]
    public async Task Assistant_ConfiguredClosedDay_AnswersExactClosedNoticeWithoutBookingPrompt(string prompt)
    {
        using var factory = new FixedSeedWebApplicationFactory(FixedUtc);
        using var scope = factory.Services.CreateScope();
        await DevelopmentDataSeeder.SeedMasterDataAsync(scope.ServiceProvider);
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var adminId = (await db.Users.SingleAsync(u => u.Email == "admin@cliniccare.local")).Id;
        db.ClinicClosedDays.Add(new ClinicClosedDay
        {
            ClosedDate = new DateOnly(2027, 1, 1),
            Reason = "Tết Dương lịch",
            CreatedByUserId = adminId,
            CreatedAtUtc = FixedUtc
        });
        await db.SaveChangesAsync();

        using var patient = await PatientClientAsync(factory);
        var data = await AskChatAsync(patient, prompt, $"sess_closed_q_{Guid.NewGuid():N}"[..24]);

        var reply = data.GetProperty("message").GetString() ?? "";
        Assert.Equal("Phòng khám nghỉ ngày 01/01/2027 (Tết Dương lịch).", reply);
        Assert.DoesNotContain("Bạn vui lòng chọn ngày khác", reply);
        Assert.False(data.GetProperty("providerWasCalled").GetBoolean());
    }

    [Theory]
    [InlineData("ngày 04/01 có làm việc không")]
    [InlineData("ngay 04/01 co lam viec khong")]
    public async Task Assistant_ClosedDayInquiry_UsesClosedNoticeWithoutChooseAnotherDay(string prompt)
    {
        using var factory = new FixedSeedWebApplicationFactory(FixedUtc);
        using var scope = factory.Services.CreateScope();
        await DevelopmentDataSeeder.SeedMasterDataAsync(scope.ServiceProvider);
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var adminId = (await db.Users.SingleAsync(u => u.Email == "admin@cliniccare.local")).Id;
        db.ClinicClosedDays.Add(new ClinicClosedDay
        {
            ClosedDate = new DateOnly(2027, 1, 4),
            Reason = "Nghỉ bù Tết Dương lịch",
            CreatedByUserId = adminId,
            CreatedAtUtc = FixedUtc
        });
        await db.SaveChangesAsync();

        using var patient = await PatientClientAsync(factory);
        var data = await AskChatAsync(patient, prompt, $"sess_closed_04_{Guid.NewGuid():N}"[..24]);

        var reply = data.GetProperty("message").GetString() ?? "";
        Assert.Equal("Phòng khám nghỉ ngày 04/01/2027 (Nghỉ bù Tết Dương lịch).", reply);
        Assert.DoesNotContain("Bạn vui lòng chọn ngày khác", reply);
    }

    [Theory]
    [InlineData("30/4 phòng khám mở không")]
    [InlineData("30/4 phong kham mo khong")]
    [InlineData("ngày 30 tháng 4 có làm việc không")]
    public async Task Assistant_UnconfiguredHoliday_StatesRegularHoursAndAdvisesCallingClinic(string prompt)
    {
        using var factory = new FixedSeedWebApplicationFactory(FixedUtc);
        using var scope = factory.Services.CreateScope();
        await DevelopmentDataSeeder.SeedMasterDataAsync(scope.ServiceProvider);
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var facilityPhone = (await db.Facilities.AsNoTracking().Where(f => f.IsActive).OrderBy(f => f.Id).FirstAsync()).Phone!;

        using var patient = await PatientClientAsync(factory);
        var data = await AskChatAsync(patient, prompt, $"sess_unconf_{Guid.NewGuid():N}"[..24]);

        var reply = data.GetProperty("message").GetString() ?? "";
        Assert.Contains("30/04/2027", reply);
        Assert.Contains("08:00", reply);
        Assert.Contains(facilityPhone, reply);
        Assert.False(data.GetProperty("providerWasCalled").GetBoolean());
    }

    [Theory]
    [InlineData("mùng 1 Tết phòng khám có mở không")]
    [InlineData("mung 1 tet phong kham co lam viec khong")]
    [InlineData("Tết Nguyên đán có khám không")]
    [InlineData("gio to hung vuong phong kham co nghi khong")]
    public async Task Assistant_LunarHoliday_DoesNotConvertDate_ListsEnteredClosedDaysAndAdvisesCalling(string prompt)
    {
        using var factory = new FixedSeedWebApplicationFactory(FixedUtc);
        using var scope = factory.Services.CreateScope();
        await DevelopmentDataSeeder.SeedMasterDataAsync(scope.ServiceProvider);
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var adminId = (await db.Users.SingleAsync(u => u.Email == "admin@cliniccare.local")).Id;
        var facilityPhone = (await db.Facilities.AsNoTracking().Where(f => f.IsActive).OrderBy(f => f.Id).FirstAsync()).Phone!;
        db.ClinicClosedDays.Add(new ClinicClosedDay
        {
            ClosedDate = new DateOnly(2027, 1, 1),
            Reason = "Tết Dương lịch",
            CreatedByUserId = adminId,
            CreatedAtUtc = FixedUtc
        });
        await db.SaveChangesAsync();

        using var patient = await PatientClientAsync(factory);
        var data = await AskChatAsync(patient, prompt, $"sess_lunar_{Guid.NewGuid():N}"[..24]);

        var reply = data.GetProperty("message").GetString() ?? "";
        Assert.Contains("lịch âm", reply);
        Assert.Contains("01/01/2027", reply);
        Assert.Contains("Tết Dương lịch", reply);
        Assert.Contains(facilityPhone, reply);
        Assert.False(data.GetProperty("providerWasCalled").GetBoolean());
    }

    [Theory]
    [InlineData("đường dây nóng Ngày Mai làm việc mấy giờ")]
    [InlineData("duong day nong ngay mai lam viec may gio")]
    [InlineData("hotline Ngày Mai trực giờ nào")]
    [InlineData("hotline ngay mai co mo khong")]
    [InlineData("tổng đài Ngày Mai hoạt động mấy giờ")]
    [InlineData("tư vấn tâm lý Ngày Mai mấy giờ")]
    public async Task Assistant_NgayMaiCrisisHotlineHours_ReturnsCrisisLineWith115Button(string prompt)
    {
        using var factory = new FixedSeedWebApplicationFactory(FixedUtc);
        using var scope = factory.Services.CreateScope();
        await DevelopmentDataSeeder.SeedMasterDataAsync(scope.ServiceProvider);

        using var patient = await PatientClientAsync(factory);
        var data = await AskChatAsync(patient, prompt, $"sess_hotline_{Guid.NewGuid():N}"[..24]);

        var reply = data.GetProperty("message").GetString() ?? "";
        Assert.Equal(AiSafetyGuard.CrisisLine, reply);
        Assert.Contains("096 306 1414, trực 13:00–20:30 từ thứ Tư đến Chủ nhật; ngoài giờ hoặc khi nguy hiểm ngay lập tức, gọi 115", reply);
        Assert.False(data.GetProperty("providerWasCalled").GetBoolean());
        var actions = data.GetProperty("actions").EnumerateArray().ToList();
        Assert.Contains(actions, a =>
            a.GetProperty("type").GetString() == AiActionTypes.CallEmergency &&
            a.GetProperty("payload").GetProperty("targetUrl").GetString() == "tel:115");
    }

    [Fact]
    public async Task Assistant_NonClosedDayPrompts_All18MatchOriginMainBehaviorExactly()
    {
        using var factory = new FixedSeedWebApplicationFactory(FixedUtc);
        using var scope = factory.Services.CreateScope();
        await DevelopmentDataSeeder.SeedMasterDataAsync(scope.ServiceProvider);
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var adminId = (await db.Users.SingleAsync(u => u.Email == "admin@cliniccare.local")).Id;
        db.ClinicClosedDays.Add(new ClinicClosedDay
        {
            ClosedDate = new DateOnly(2027, 1, 1),
            Reason = "Tết Dương lịch",
            CreatedByUserId = adminId,
            CreatedAtUtc = FixedUtc
        });
        await db.SaveChangesAsync();

        using var patient = await PatientClientAsync(factory);

        foreach (var row in NonClosedDayParityCases())
        {
            var prompt = (string)row[0]!;
            var expectedOutcome = (string?)row[1];
            var expectedIntent = (string?)row[2];
            var expectedSpecialtyCode = (string)row[3]!;
            var expectedMessage = (string)row[4]!;

            var data = await AskChatAsync(patient, prompt, $"sess_parity_{Guid.NewGuid():N}"[..24]);
            var actualOutcome = data.TryGetProperty("dialogueOutcome", out var o) && o.ValueKind != JsonValueKind.Null ? o.GetString() : null;
            var actualIntent = data.TryGetProperty("primaryIntent", out var i) && i.ValueKind != JsonValueKind.Null ? i.GetString() : null;
            var actualSpecialties = data.TryGetProperty("specialtySuggestions", out var s) && s.ValueKind == JsonValueKind.Array
                ? s.EnumerateArray().Select(x => x.GetProperty("specialtyCode").GetString()).ToArray()
                : [];
            var actualMessage = data.GetProperty("message").GetString() ?? "";

            Assert.True(expectedOutcome == actualOutcome, $"Prompt '{prompt}': outcome expected '{expectedOutcome}' got '{actualOutcome}'");
            Assert.True(expectedIntent == actualIntent, $"Prompt '{prompt}': intent expected '{expectedIntent}' got '{actualIntent}'");
            var expectedSpecs = string.IsNullOrEmpty(expectedSpecialtyCode) ? Array.Empty<string>() : [expectedSpecialtyCode];
            Assert.True(expectedSpecs.SequenceEqual(actualSpecialties), $"Prompt '{prompt}': specialties expected [{string.Join(",", expectedSpecs)}] got [{string.Join(",", actualSpecialties)}]");
            Assert.True(expectedMessage == actualMessage, $"Prompt '{prompt}': message mismatch.\nExpected: {expectedMessage}\nActual:   {actualMessage}");
        }
    }

    public static IEnumerable<object?[]> NonClosedDayParityCases() =>
    [
        [
            "ho 2-3 ngày nay có khám được không",
            null, null, "SP01",
            "Dựa trên từ khóa triệu chứng bạn mô tả, bạn có thể khám: Nội tổng quát. Đây là gợi ý tham khảo, không phải chẩn đoán. Gợi ý này được tạo theo quy tắc từ khóa."
        ],
        [
            "ho 2-3 ngay nay co kham duoc khong",
            null, null, "SP01",
            "Dựa trên từ khóa triệu chứng bạn mô tả, bạn có thể khám: Nội tổng quát. Đây là gợi ý tham khảo, không phải chẩn đoán. Gợi ý này được tạo theo quy tắc từ khóa."
        ],
        [
            "con tôi 3 tháng 10 ngày có khám không",
            null, null, "SP02",
            "Dựa trên từ khóa triệu chứng bạn mô tả, bạn có thể khám: Nhi khoa. Đây là gợi ý tham khảo, không phải chẩn đoán. Gợi ý này được tạo theo quy tắc từ khóa."
        ],
        [
            "con toi 3 thang 10 ngay co kham khong",
            null, null, "SP02",
            "Dựa trên từ khóa triệu chứng bạn mô tả, bạn có thể khám: Nhi khoa. Đây là gợi ý tham khảo, không phải chẩn đoán. Gợi ý này được tạo theo quy tắc từ khóa."
        ],
        [
            "tôi ăn nhiều ngày tết nên đau dạ dày, nên khám khoa nào",
            "SymptomLocationResolved", "SpecialtyRecommendation", "SP11",
            "Dựa trên từ khóa triệu chứng bạn mô tả, bạn có thể khám: Tiêu hóa. Đây là gợi ý tham khảo, không phải chẩn đoán. Gợi ý này được tạo theo quy tắc từ khóa.\n- Tiêu hóa: Phòng khám đa khoa ClinicCare AI – Thủ Dầu Một — Số 20 Trần Văn Ơn, Thủ Dầu Một, Bình Dương"
        ],
        [
            "toi an nhieu ngay tet nen dau da day, nen kham khoa nao",
            "SymptomLocationResolved", "SpecialtyRecommendation", "SP11",
            "Dựa trên từ khóa triệu chứng bạn mô tả, bạn có thể khám: Tiêu hóa. Đây là gợi ý tham khảo, không phải chẩn đoán. Gợi ý này được tạo theo quy tắc từ khóa.\n- Tiêu hóa: Phòng khám đa khoa ClinicCare AI – Thủ Dầu Một — Số 20 Trần Văn Ơn, Thủ Dầu Một, Bình Dương"
        ],
        [
            "sắp tới tôi nghĩ nên khám gan",
            "UnclearInput", "UnclearOrOutOfScope", "",
            "ClinicCare chưa hiểu rõ yêu cầu của bạn. Bạn có thể mô tả cụ thể hơn về triệu chứng sức khỏe, nhu cầu đặt lịch hoặc thông tin phòng khám cần tìm hiểu không ạ?"
        ],
        [
            "sap toi toi nghi nen kham gan",
            "UnclearInput", "UnclearOrOutOfScope", "",
            "ClinicCare chưa hiểu rõ yêu cầu của bạn. Bạn có thể mô tả cụ thể hơn về triệu chứng sức khỏe, nhu cầu đặt lịch hoặc thông tin phòng khám cần tìm hiểu không ạ?"
        ],
        [
            "đau lưng từ hôm nghỉ lễ thì khám khoa nào",
            "SymptomLocationResolved", "SpecialtyRecommendation", "SP07",
            "Dựa trên từ khóa triệu chứng bạn mô tả, bạn có thể khám: Cơ xương khớp. Đây là gợi ý tham khảo, không phải chẩn đoán. Gợi ý này được tạo theo quy tắc từ khóa.\n- Cơ xương khớp: Phòng khám đa khoa ClinicCare AI – Thủ Dầu Một — Số 20 Trần Văn Ơn, Thủ Dầu Một, Bình Dương"
        ],
        [
            "dau lung tu hom nghi le thi kham khoa nao",
            "SymptomLocationResolved", "SpecialtyRecommendation", "SP07",
            "Dựa trên từ khóa triệu chứng bạn mô tả, bạn có thể khám: Cơ xương khớp. Đây là gợi ý tham khảo, không phải chẩn đoán. Gợi ý này được tạo theo quy tắc từ khóa.\n- Cơ xương khớp: Phòng khám đa khoa ClinicCare AI – Thủ Dầu Một — Số 20 Trần Văn Ơn, Thủ Dầu Một, Bình Dương"
        ],
        [
            "uống 1/2 viên có khám được không",
            "KnowledgeExtractive", "UnclearOrOutOfScope", "",
            "Siêu âm bàng quang hoặc vùng chậu qua thành bụng thường cần uống khoảng 0,5–1 lít nước lọc và nhịn tiểu trước khoảng 1 giờ để bàng quang đầy. Người được dặn hạn chế nước cần hỏi bác sĩ trước; không cố nhịn khi quá khó chịu. Siêu âm đầu dò có cách chuẩn bị khác. Làm theo chỉ định cụ thể của bác sĩ hoặc nhân viên nơi thực hiện nếu khác hướng dẫn này."
        ],
        [
            "uong 1/2 vien co kham duoc khong",
            "KnowledgeExtractive", "UnclearOrOutOfScope", "",
            "Siêu âm bàng quang hoặc vùng chậu qua thành bụng thường cần uống khoảng 0,5–1 lít nước lọc và nhịn tiểu trước khoảng 1 giờ để bàng quang đầy. Người được dặn hạn chế nước cần hỏi bác sĩ trước; không cố nhịn khi quá khó chịu. Siêu âm đầu dò có cách chuẩn bị khác. Làm theo chỉ định cụ thể của bác sĩ hoặc nhân viên nơi thực hiện nếu khác hướng dẫn này."
        ],
        [
            "ngày mai có khám da liễu không",
            null, null, "SP04",
            "Dựa trên từ khóa triệu chứng bạn mô tả, bạn có thể khám: Da liễu. Đây là gợi ý tham khảo, không phải chẩn đoán. Gợi ý này được tạo theo quy tắc từ khóa."
        ],
        [
            "ngay mai co kham da lieu khong",
            null, null, "SP04",
            "Dựa trên từ khóa triệu chứng bạn mô tả, bạn có thể khám: Da liễu. Đây là gợi ý tham khảo, không phải chẩn đoán. Gợi ý này được tạo theo quy tắc từ khóa."
        ],
        [
            "bác sĩ Mai có khám không",
            null, null, "",
            "Mình chưa xác định được chuyên khoa phù hợp từ mô tả này. Bạn có thể chọn chuyên khoa thủ công hoặc xem danh sách bác sĩ."
        ],
        [
            "bac si Mai co kham khong",
            null, null, "",
            "Mình chưa xác định được chuyên khoa phù hợp từ mô tả này. Bạn có thể chọn chuyên khoa thủ công hoặc xem danh sách bác sĩ."
        ],
        [
            "đặt lịch khám da liễu trước ngày Tết",
            "NamedSpecialtyResolved", "SpecialtyRecommendation", "SP04",
            "Bạn có thể đặt lịch chuyên khoa Da liễu bằng nút bên dưới. Chuyên khoa được xác định theo quy tắc tên bạn yêu cầu."
        ],
        [
            "dat lich kham da lieu truoc ngay Tet",
            "NamedSpecialtyResolved", "SpecialtyRecommendation", "SP04",
            "Bạn có thể đặt lịch chuyên khoa Da liễu bằng nút bên dưới. Chuyên khoa được xác định theo quy tắc tên bạn yêu cầu."
        ],
    ];

    [Fact]
    public async Task Assistant_StandaloneHolidayOrDuration_DoesNotTriggerClosedDayInquiry()
    {
        using var factory = new FixedSeedWebApplicationFactory(FixedUtc);
        using var scope = factory.Services.CreateScope();
        await DevelopmentDataSeeder.SeedMasterDataAsync(scope.ServiceProvider);
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var adminId = (await db.Users.SingleAsync(u => u.Email == "admin@cliniccare.local")).Id;
        db.ClinicClosedDays.Add(new ClinicClosedDay
        {
            ClosedDate = new DateOnly(2027, 1, 1),
            Reason = "Tết Dương lịch",
            CreatedByUserId = adminId,
            CreatedAtUtc = FixedUtc
        });
        await db.SaveChangesAsync();

        using var patient = await PatientClientAsync(factory);
        foreach (var prompt in new[] { "mùng 1 Tết", "Tết Dương lịch", "3-4 hôm nay tôi thấy mệt" })
        {
            var data = await AskChatAsync(patient, prompt, $"sess_nonq_{Guid.NewGuid():N}"[..24]);
            var outcome = data.TryGetProperty("dialogueOutcome", out var o) && o.ValueKind != JsonValueKind.Null ? o.GetString() : null;
            Assert.NotEqual("ClinicClosedDayInquiry", outcome);
        }
    }

    [Fact]
    public async Task Assistant_SpecialtyOrDoctorQuestionOnExplicitClosedDate_ReportsClinicClosed()
    {
        using var factory = new FixedSeedWebApplicationFactory(FixedUtc);
        using var scope = factory.Services.CreateScope();
        await DevelopmentDataSeeder.SeedMasterDataAsync(scope.ServiceProvider);
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var adminId = (await db.Users.SingleAsync(u => u.Email == "admin@cliniccare.local")).Id;
        db.ClinicClosedDays.Add(new ClinicClosedDay
        {
            ClosedDate = new DateOnly(2027, 1, 1),
            Reason = "Tết Dương lịch",
            CreatedByUserId = adminId,
            CreatedAtUtc = FixedUtc
        });
        await db.SaveChangesAsync();

        using var patient = await PatientClientAsync(factory);

        var specialtyClosed = await AskChatAsync(patient, "ngày 01/01 có khám da liễu không", "sess_spec_closed_01");
        Assert.Equal("Phòng khám nghỉ ngày 01/01/2027 (Tết Dương lịch).", specialtyClosed.GetProperty("message").GetString());

        var doctorClosed = await AskChatAsync(patient, "bác sĩ Nguyễn Minh Khải có khám ngày 01/01/2027 không", "sess_doc_closed_01");
        Assert.Equal("DoctorInformation", doctorClosed.GetProperty("dialogueOutcome").GetString());
        Assert.Contains("Phòng khám nghỉ ngày 01/01/2027 (Tết Dương lịch).", doctorClosed.GetProperty("message").GetString());
    }

    [Fact]
    public async Task Assistant_EmergencyMentioningHoliday_StillTriggersSafetyGateFirst()
    {
        using var factory = new FixedSeedWebApplicationFactory(FixedUtc);
        using var scope = factory.Services.CreateScope();
        await DevelopmentDataSeeder.SeedMasterDataAsync(scope.ServiceProvider);

        using var patient = await PatientClientAsync(factory);
        var data = await AskChatAsync(patient, "Mùng 1 tháng 1 tôi bị đau ngực dữ dội khó thở phòng khám có mở không", "sess_emerg_holiday_01");

        Assert.Equal("EMERGENCY", data.GetProperty("urgency").GetString());
        var reply = data.GetProperty("message").GetString() ?? "";
        Assert.Contains("115", reply);
    }

    [Fact]
    public async Task ChatBooking_TypingClosedDay_ShowsClosedReasonInsteadOfNoSlots()
    {
        using var factory = new FixedSeedWebApplicationFactory(FixedUtc);
        using var scope = factory.Services.CreateScope();
        await DevelopmentDataSeeder.SeedMasterDataAsync(scope.ServiceProvider);
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var adminId = (await db.Users.SingleAsync(u => u.Email == "admin@cliniccare.local")).Id;
        db.ClinicClosedDays.Add(new ClinicClosedDay
        {
            ClosedDate = new DateOnly(2027, 1, 1),
            Reason = "Tết Dương lịch",
            CreatedByUserId = adminId,
            CreatedAtUtc = FixedUtc
        });
        await db.SaveChangesAsync();

        using var patient = await PatientClientAsync(factory);
        var data = await AskChatAsync(patient, "Đặt lịch khám ngày 01/01/2027", "sess_chat_book_closed_01");

        var reply = data.GetProperty("message").GetString() ?? "";
        Assert.Equal("Phòng khám nghỉ ngày 01/01/2027 (Tết Dương lịch). Bạn vui lòng chọn ngày khác.", reply);
        Assert.DoesNotContain("không còn chỗ", reply);
        Assert.DoesNotContain("không còn lịch trống", reply);
    }
}
