using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection.Extensions;
using System.Text.Json;
using ClinicManagement.Application.Common.Interfaces;
using ClinicManagement.Domain.Enums;
using ClinicManagement.Infrastructure.AI.Planning;
using ClinicManagement.Infrastructure.AI.Tools;
using ClinicManagement.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using static ClinicManagement.IntegrationTests.CopilotWaveBTestData;

namespace ClinicManagement.IntegrationTests;

[Collection(AiPhase12AcceptanceCollection.Name)]
public sealed class StaffPeriodFollowUpTests(CustomWebApplicationFactory factory) : IntegrationTestBase(factory)
{
    [Fact]
    public void Unfinished_month_is_compared_with_the_same_days_of_last_month()
    {
        var comparison = Compare("2026-12-01", "2026-12-03", "2026-12-03");
        Assert.True(comparison.IsPartial);
        Assert.Equal((D("2026-12-01"), D("2026-12-03")), (comparison.Current.From, comparison.Current.To));
        Assert.Equal((D("2026-11-01"), D("2026-11-03")), (comparison.Previous.From, comparison.Previous.To));
        Assert.Equal((D("2026-11-01"), D("2026-11-30")), (comparison.FullPrevious.From, comparison.FullPrevious.To));
        Assert.Equal("Tháng này tính đến 03/12", comparison.CurrentLabel);
        Assert.Equal("Cùng số ngày kỳ trước (01/11 – 03/11/2026)", comparison.PreviousLabel);
        Assert.Equal("Cả kỳ trước (01/11/2026 – 30/11/2026)", comparison.FullPreviousLabel);
    }

    [Theory]
    [InlineData("2026-11-30", "2026-12-06", "2026-12-02", "2026-11-23", "2026-11-25", "2026-11-29", "Tuần này tính đến 02/12")]
    [InlineData("2026-10-01", "2026-11-20", "2026-11-20", "2026-07-01", "2026-08-20", "2026-09-30", "Quý này tính đến 20/11")]
    [InlineData("2027-03-01", "2027-03-30", "2027-03-30", "2027-02-01", "2027-02-28", "2027-02-28", "Tháng này tính đến 30/03")]
    public void Unfinished_week_and_quarter_use_the_same_number_of_days(string from, string to, string today,
        string prevFrom, string prevTo, string fullTo, string label)
    {
        var comparison = Compare(from, to, today);
        Assert.Equal((D(prevFrom), D(prevTo)), (comparison.Previous.From, comparison.Previous.To));
        Assert.Equal(D(fullTo), comparison.FullPrevious.To);
        Assert.Equal(label, comparison.CurrentLabel);
    }

    [Theory]
    [InlineData("2026-03-01", "2026-03-31", "2026-12-03")]
    [InlineData("2026-11-30", "2026-12-06", "2026-12-07")]
    [InlineData("2026-12-02", "2026-12-02", "2026-12-02")]
    public void Finished_or_single_day_periods_keep_the_whole_previous_period(string from, string to, string today)
    {
        var current = new StaffCopilotPeriod(D(from), D(to));
        var comparison = Compare(from, to, today);
        Assert.False(comparison.IsPartial);
        Assert.Equal(current, comparison.Current);
        Assert.Equal(RoleCopilotToolHandler.PreviousPeriod(current), comparison.Previous);
    }

    [Fact]
    public void Previous_period_with_partial_data_says_where_the_data_starts()
    {
        var october = new StaffCopilotPeriod(D("2026-10-01"), D("2026-10-31"));
        Assert.Equal("Kỳ trước chỉ có dữ liệu từ 08/10/2026", StaffPeriodComparison.DataStartNote(D("2026-10-08"), october));
        Assert.Equal("Kỳ trước chưa có dữ liệu (dữ liệu trong hệ thống bắt đầu từ 05/11/2026)",
            StaffPeriodComparison.DataStartNote(D("2026-11-05"), october));
        Assert.Null(StaffPeriodComparison.DataStartNote(D("2026-09-30"), october));
        Assert.Null(StaffPeriodComparison.DataStartNote(null, october));
    }

    [Fact]
    public async Task Admin_revenue_follow_ups_reuse_the_metric_for_a_new_period_and_by_department()
    {
        var today = Today();
        using var admin = await CreateAuthenticatedClientAsync("admin@test.com");
        await CheckRevenuePeriods(admin, today);
    }

    [Theory]
    [InlineData("2027-04-01")]
    [InlineData("2027-01-01")]
    [InlineData("2027-01-04")]
    [InlineData("2027-01-15")]
    public async Task Revenue_follow_ups_keep_the_requested_calendar_unit(string date)
    {
        var clock = new VietnamYearBusinessCodeTests.FixedClock($"{date}T03:00:00Z");
        using var app = Factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IDateTimeProvider>();
            services.AddSingleton<IDateTimeProvider>(clock);
        }));
        using var authenticated = await CreateAuthenticatedClientAsync("admin@test.com");
        using var admin = app.CreateClient();
        admin.DefaultRequestHeaders.Authorization = authenticated.DefaultRequestHeaders.Authorization;
        await CheckRevenuePeriods(admin, D(date));
    }

    private static async Task CheckRevenuePeriods(HttpClient admin, DateOnly today)
    {
        var session = NewSession();

        var month = await Turn(admin, session, "So sánh doanh thu tháng này với tháng trước");
        Assert.Contains("admin.compare_revenue", Tools(month));
        var monthPeriod = StaffCopilotPeriod.Parse("thang nay", today)!;
        var monthComparison = StaffPeriodComparison.Build(monthPeriod, StaffCopilotPeriod.Parse("thang truoc", today)!, today, "thang nay");
        Assert.Equal($"Tháng này tính đến {today:dd/MM}", monthComparison.CurrentLabel);
        Assert.StartsWith(monthComparison.Current.Label, Message(month));
        Assert.Contains(monthComparison.CurrentLabel, Message(month));
        var table = Table(Lookup(month), "So sánh doanh thu")!.Value;
        Assert.StartsWith(monthComparison.CurrentLabel, Columns(table)[1]);
        Assert.Contains(monthComparison.Current.Label, Columns(table)[1]);
        Assert.Equal(monthComparison.PreviousLabel, Columns(table)[2]);
        Assert.Equal(monthComparison.IsPartial, Columns(table).Contains($"Tham khảo: cả kỳ trước ({monthComparison.FullPrevious.Label})"));

        var week = await Turn(admin, session, "Thế còn tuần này?");
        Assert.Equal(["admin.compare_revenue"], Tools(week));
        var weekPeriod = StaffCopilotPeriod.Parse("tuan nay", today)!;
        var weekComparison = StaffPeriodComparison.Build(weekPeriod, StaffCopilotPeriod.Parse("tuan truoc", today)!, today, "tuan nay");
        Assert.Equal($"Tuần này tính đến {today:dd/MM}", weekComparison.CurrentLabel);
        Assert.StartsWith(weekComparison.Current.Label, Message(week));
        Assert.Contains(weekComparison.CurrentLabel, Message(week));
        Assert.StartsWith(weekComparison.CurrentLabel, Columns(Table(Lookup(week), "So sánh doanh thu")!.Value)[1]);

        var departments = await Turn(admin, session, "Vậy khoa nào đóng góp nhiều nhất?");
        Assert.Equal(["admin.revenue_by_department"], Tools(departments));
        Assert.NotNull(Table(Lookup(departments), "Doanh thu theo khoa"));
        Assert.StartsWith(weekPeriod.Label, Message(departments));
    }

    [Fact]
    public async Task Staff_follow_up_moves_to_the_newest_topic_instead_of_sticking_to_revenue()
    {
        var admin = await CreateAuthenticatedClientAsync("admin@test.com");
        var session = NewSession();
        await Turn(admin, session, "So sánh doanh thu tháng này với tháng trước");
        var noShows = await Turn(admin, session, "Khoa nào hay bị vắng mặt?");
        Assert.DoesNotContain("admin.compare_revenue", Tools(noShows));

        var week = await Turn(admin, session, "Còn tuần này thì sao?");
        Assert.DoesNotContain("admin.compare_revenue", Tools(week));
        Assert.DoesNotContain("admin.revenue_by_department", Tools(week));
    }

    [Fact]
    public async Task Staff_follow_up_without_an_earlier_question_is_not_guessed()
    {
        var reply = await Turn(await CreateAuthenticatedClientAsync("admin@test.com"), NewSession(), "Còn tuần này thì sao?");
        Assert.DoesNotContain("admin.compare_revenue", Tools(reply));
    }

    [Fact]
    public async Task Admin_and_reception_count_future_appointments_by_status_and_specialty()
    {
        var nextWeek = await SeedNextWeekAsync();
        var admin = await Turn(await CreateAuthenticatedClientAsync("admin@test.com"), NewSession(), "Tuần sau có bao nhiêu lịch đã xác nhận?");
        Assert.Equal(["admin.count_appointments"], Tools(admin));
        Assert.StartsWith(nextWeek.Label, Message(admin));
        Assert.Matches(@"Có \d+ lịch hẹn đã xác nhận\.", Message(admin));
        Assert.NotNull(Table(Lookup(admin), "Theo chuyên khoa"));

        var reception = await CreateAuthenticatedClientAsync("rec@test.com");
        var session = NewSession();
        var counted = await Turn(reception, session, "Tuần sau có bao nhiêu lịch đã xác nhận?");
        Assert.Equal(["reception.list_appointments_by_date"], Tools(counted));
        Assert.Matches(@"Có \d+ lịch hẹn đã xác nhận\.", Message(counted));
        var ranked = await Turn(reception, session, "Khoa nào đông nhất?");
        Assert.Equal(["reception.list_appointments_by_date"], Tools(ranked));
        Assert.NotNull(Table(Lookup(ranked), "Xếp hạng theo chuyên khoa"));
    }

    [Fact]
    public async Task Doctor_comparison_with_a_partly_recorded_previous_month_notes_it_and_skips_the_return_visit_percentage()
    {
        await SeedDoctorMonthsAsync();
        var reply = await Turn(await CreateAuthenticatedClientAsync("doc@test.com"), NewSession(), "Thống kê tháng 9/2012 so với tháng 8/2012");

        Assert.Contains("Kỳ trước chỉ có dữ liệu từ 20/08/2012", Message(reply));
        var compared = Table(Lookup(reply), "So với kỳ trước (01/08/2012 – 31/08/2012)")!.Value;
        Assert.Contains("Kỳ trước chỉ có dữ liệu từ 20/08/2012", compared.GetProperty("title").GetString());
        var returning = Row(compared, "Bệnh nhân tái khám");
        Assert.Equal(["—", "Không so sánh được"], returning[3..]);
        Assert.EndsWith("%", Row(compared, "Tổng ca")[4]);
    }

    private static StaffPeriodComparison Compare(string from, string to, string today)
    {
        var current = new StaffCopilotPeriod(D(from), D(to));
        return StaffPeriodComparison.Build(current, RoleCopilotToolHandler.PreviousPeriod(current), D(today));
    }

    private static DateOnly D(string value) => DateOnly.Parse(value);

    private DateOnly Today()
    {
        using var scope = Factory.Services.CreateScope();
        return scope.ServiceProvider.GetRequiredService<IDateTimeProvider>().VietnamToday;
    }

    private async Task<StaffCopilotPeriod> SeedNextWeekAsync()
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var nextWeek = StaffCopilotPeriod.Parse("tuan sau", scope.ServiceProvider.GetRequiredService<IDateTimeProvider>().VietnamToday)!;
        var facility = await FacilityAsync(db);
        var patient = await PatientAsync(db, facility, "Người bệnh đếm lịch tuần sau");
        await AppointmentAsync(db, facility, patient.Id, nextWeek.From.AddDays(1), new TimeOnly(7, 15), AppointmentStatus.Confirmed, DoctorEntityId, SpecialtyEntityId);
        await AppointmentAsync(db, facility, patient.Id, nextWeek.From.AddDays(2), new TimeOnly(7, 15), AppointmentStatus.Pending, DoctorEntityId, SpecialtyEntityId);
        return nextWeek;
    }

    private async Task SeedDoctorMonthsAsync()
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        if (db.Patients.Any(p => p.FullName == "Người bệnh dữ liệu dở dang A")) return;
        var facility = await FacilityAsync(db);
        var a = await PatientAsync(db, facility, "Người bệnh dữ liệu dở dang A");
        var b = await PatientAsync(db, facility, "Người bệnh dữ liệu dở dang B");
        await VisitAsync(db, facility, a.Id, new DateOnly(2012, 8, 20), VisitStatus.Completed, DoctorEntityId);
        await VisitAsync(db, facility, a.Id, new DateOnly(2012, 9, 5), VisitStatus.Completed, DoctorEntityId);
        await VisitAsync(db, facility, b.Id, new DateOnly(2012, 9, 6), VisitStatus.Completed, DoctorEntityId);
    }

    private static async Task<JsonElement> Turn(HttpClient client, string session, string message) =>
        await AiFollowUpContextTests.CopilotTurnAsync(client, session, message);

    private static string[] Tools(JsonElement reply) =>
        reply.GetProperty("executedToolNames").EnumerateArray().Select(t => t.GetString()!).ToArray();

    private static string[] Columns(JsonElement table) =>
        table.GetProperty("columns").EnumerateArray().Select(c => c.GetString()!).ToArray();

    private static string NewSession() => $"sess_{Guid.NewGuid():N}";
}
