using ClinicManagement.Infrastructure.AI.Semantic;
using Microsoft.Extensions.DependencyInjection;
using Xunit.Abstractions;

namespace ClinicManagement.IntegrationTests;

// Phrasings the keyword layer misses; they only measure the bge-m3 layer, so they run with RUN_CLINIC_COMBINED_HOLDOUT=1.
public sealed class ClinicSemanticLiveVariantTests(ClinicLiveRoutingFactory factory, ITestOutputHelper output)
    : IntegrationTestBase(factory), IClassFixture<ClinicLiveRoutingFactory>
{
    private static readonly (string Role, string Question, string Expected)[] Cases =
    [
        ("patient", "Gối phải nhức khi đi bộ xuống dốc mấy hôm nay", "SP07"),
        ("patient", "Mắt trái đỏ và cứ chảy nước từ lúc ngủ dậy", "SP10"),
        ("patient", "mat bi do, com, nuoc mat chay nhieu", "SP10"),
        ("patient", "Thời tiết ngày mai có mưa không?", "outside"),
        ("patient", "Kể tên vài bộ phim hay năm nay", "outside"),
        ("patient", "Dịch sang tiếng Anh câu chào buổi sáng", "outside"),
        ("doctor", "Chiều nay tôi khám cho những bệnh nhân nào?", "doctor.list_cases_by_date"),
        ("doctor", "Bệnh nào tôi gặp nhiều nhất trong tuần?", "doctor.period_stats"),
        ("doctor", "Mai Quỳnh Tâm có tiền sử dị ứng thuốc không?", "doctor.patient_allergies"),
        ("doctor", "mai quynh tam di ung gi khong", "doctor.patient_allergies"),
        ("admin", "Đối chiếu doanh thu quý hiện tại và quý trước", "admin.compare_revenue"),
        ("admin", "doanh thu quy nay va quy truoc chenh lech bao nhieu", "admin.compare_revenue"),
        ("admin", "Tuần sau có bác sĩ nào xin nghỉ không?", "admin.list_leaves_by_date"),
        ("admin", "Tuần tới chuyên khoa nào được đặt nhiều nhất?", "admin.department_occupancy"),
        ("reception", "Danh sách khách hẹn hôm nay vẫn chưa có mặt", "reception.list_appointments_by_date"),
    ];

    [Fact]
    public async Task Measure_keyword_misses_with_the_semantic_layer()
    {
        if (!ClinicLiveRoutingFactory.RunLive) return;

        Assert.True(await factory.Services.GetRequiredService<ClinicSemanticRouter>().BuildIndexAsync(default));
        using var patient = await CreateAuthenticatedClientAsync("pat1@test.com");
        using var doctor = await CreateAuthenticatedClientAsync("doc@test.com");
        using var reception = await CreateAuthenticatedClientAsync("rec@test.com");
        using var admin = await CreateAuthenticatedClientAsync("admin@test.com");
        var hits = 0;
        foreach (var (role, question, expected) in Cases)
        {
            var route = role switch
            {
                "patient" => await ClinicCombinedRoutingTests.PatientRouteAsync(patient, question),
                "doctor" => await ClinicCombinedRoutingTests.StaffRouteAsync(doctor, question),
                "reception" => await ClinicCombinedRoutingTests.StaffRouteAsync(reception, question),
                _ => await ClinicCombinedRoutingTests.StaffRouteAsync(admin, question)
            };
            if (route == expected) hits++;
            output.WriteLine($"{(route == expected ? "ok  " : "miss")} {question} -> {route ?? "(none)"}");
        }
        output.WriteLine($"semantic layer: {hits}/{Cases.Length}");
    }
}
