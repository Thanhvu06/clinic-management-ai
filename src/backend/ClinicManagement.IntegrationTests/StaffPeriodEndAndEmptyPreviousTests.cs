using ClinicManagement.Application.Common.Interfaces;
using ClinicManagement.Domain.Entities;
using ClinicManagement.Domain.Enums;
using ClinicManagement.Infrastructure.AI.Planning;
using ClinicManagement.Infrastructure.AI.Tools;
using ClinicManagement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static ClinicManagement.IntegrationTests.CopilotWaveBTestData;

namespace ClinicManagement.IntegrationTests;

public sealed class StaffPeriodEndDayTests
{
    [Theory]
    [InlineData("2026-10-01", "2026-12-31", "2026-12-31", "2026-07-01", "2026-09-30", "2026-09-30", "Quý này tính đến 31/12")]
    [InlineData("2026-12-01", "2026-12-31", "2026-12-31", "2026-11-01", "2026-11-30", "2026-11-30", "Tháng này tính đến 31/12")]
    [InlineData("2026-11-01", "2026-11-30", "2026-11-30", "2026-10-01", "2026-10-30", "2026-10-31", "Tháng này tính đến 30/11")]
    [InlineData("2027-03-01", "2027-03-31", "2027-03-31", "2027-02-01", "2027-02-28", "2027-02-28", "Tháng này tính đến 31/03")]
    [InlineData("2028-03-01", "2028-03-31", "2028-03-31", "2028-02-01", "2028-02-29", "2028-02-29", "Tháng này tính đến 31/03")]
    [InlineData("2026-11-30", "2026-12-06", "2026-12-06", "2026-11-23", "2026-11-29", "2026-11-29", "Tuần này tính đến 06/12")]
    [InlineData("2026-07-01", "2026-09-30", "2026-09-30", "2026-04-01", "2026-06-30", "2026-06-30", "Quý này tính đến 30/09")]
    public void Last_day_of_the_week_month_or_quarter_is_still_an_unfinished_period(string from, string to, string today,
        string previousFrom, string previousTo, string fullPreviousTo, string label)
    {
        var current = new StaffCopilotPeriod(D(from), D(to));
        var comparison = StaffPeriodComparison.Build(current, RoleCopilotToolHandler.PreviousPeriod(current), D(today));

        Assert.True(comparison.IsPartial);
        Assert.Equal((D(from), D(today)), (comparison.Current.From, comparison.Current.To));
        Assert.Equal((D(previousFrom), D(previousTo)), (comparison.Previous.From, comparison.Previous.To));
        Assert.Equal(D(fullPreviousTo), comparison.FullPrevious.To);
        Assert.Equal(label, comparison.CurrentLabel);
    }

    [Theory]
    [InlineData("2026-10-01", "2026-12-31", "2027-01-01")]
    [InlineData("2026-11-30", "2026-12-06", "2026-12-07")]
    [InlineData("2026-07-01", "2026-09-30", "2026-10-01")]
    public void The_day_after_the_period_ends_compares_whole_periods(string from, string to, string today)
    {
        var current = new StaffCopilotPeriod(D(from), D(to));
        var comparison = StaffPeriodComparison.Build(current, RoleCopilotToolHandler.PreviousPeriod(current), D(today));
        Assert.False(comparison.IsPartial);
        Assert.Equal(current, comparison.Current);
    }

    private static DateOnly D(string value) => DateOnly.Parse(value);
}

public sealed class StaffOverviewEmptyPreviousPeriodTests(CustomWebApplicationFactory factory)
    : IntegrationTestBase(factory), IClassFixture<CustomWebApplicationFactory>
{
    [Fact]
    public async Task Admin_period_overview_without_previous_data_shows_no_zero_baseline_or_percentage()
    {
        var today = await SeedTodayCareOnlyAsync();
        var reply = await ChatAsync(await CreateAuthenticatedClientAsync("admin@test.com"), "Tổng quan tuần này");

        Assert.Contains("admin.compare_overview", Tools(reply));
        var message = Message(reply);
        Assert.Contains($"Tuần trước chưa có dữ liệu để so sánh (dữ liệu bắt đầu từ {today:dd/MM/yyyy})", message);
        Assert.DoesNotContain("bằng 0", reply.GetRawText());
        var table = Table(Lookup(reply), "So với kỳ trước")!.Value;
        foreach (var label in new[] { "Lịch hẹn", "Lượt khám", "Doanh thu", "Lịch hẹn đã hủy", "Lịch hẹn vắng mặt" })
            Assert.Equal(["Chưa có dữ liệu", "—"], Row(table, label)[2..4]);
    }

    [Fact]
    public async Task Doctor_period_stats_without_previous_data_shows_no_zero_baseline_or_percentage()
    {
        var today = await SeedTodayCareOnlyAsync();
        var reply = await ChatAsync(await CreateAuthenticatedClientAsync("doc@test.com"), "Thống kê tuần này so với tuần trước");

        Assert.Contains("doctor.period_stats", Tools(reply));
        Assert.Contains($"Tuần trước chưa có dữ liệu để so sánh (dữ liệu bắt đầu từ {today:dd/MM/yyyy})", Message(reply));
        Assert.DoesNotContain("bằng 0", reply.GetRawText());
        var card = Lookup(reply);
        var table = Table(card, "So với kỳ trước")!.Value;
        foreach (var label in new[] { "Tổng ca", "Đã khám xong", "Vắng mặt", "Đã hủy", "Thời gian khám trung bình", "Bệnh nhân tái khám" })
            Assert.Equal(["Chưa có dữ liệu", "—", "—"], Row(table, label)[2..5]);
        Assert.All(card.GetProperty("metrics").EnumerateArray(),
            metric => Assert.Equal("Kỳ trước chưa có dữ liệu", metric.GetProperty("hint").GetString()));
    }

    private static string[] Tools(System.Text.Json.JsonElement reply) =>
        reply.GetProperty("executedToolNames").EnumerateArray().Select(tool => tool.GetString()!).ToArray();

    private async Task<DateOnly> SeedTodayCareOnlyAsync()
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var clock = scope.ServiceProvider.GetRequiredService<IDateTimeProvider>();
        if (!await db.Appointments.AnyAsync())
        {
            var facilityId = await db.StaffFacilityAssignments.Where(a => a.UserId == DoctorId && a.IsActive).Select(a => a.FacilityId).FirstAsync();
            db.Appointments.Add(new Appointment
            {
                AppointmentCode = $"A-{Guid.NewGuid():N}"[..18], FacilityId = facilityId, PatientId = Patient1EntityId, DoctorId = DoctorEntityId,
                SpecialtyId = SpecialtyEntityId, AppointmentSlotId = SlotEntityId, AppointmentDate = clock.VietnamToday,
                StartTime = new(8, 0), EndTime = new(8, 30), Status = AppointmentStatus.Completed
            });
            await db.SaveChangesAsync();
        }
        Assert.Equal(clock.VietnamToday, await db.Appointments.MinAsync(a => a.AppointmentDate));
        Assert.False(await db.PatientVisits.AnyAsync(v => v.VisitDate < clock.VietnamToday));
        return clock.VietnamToday;
    }
}
