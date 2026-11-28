using ClinicManagement.Infrastructure.AI.Planning;

namespace ClinicManagement.IntegrationTests;

public sealed class StaffCopilotPeriodTests
{
    [Theory]
    [InlineData("2026-11-28", "lịch hẹn", "2026-11-28", "2026-11-28", true)]
    [InlineData("2026-11-28", "hôm nay", "2026-11-28", "2026-11-28")]
    [InlineData("2026-11-28", "hom qua", "2026-11-27", "2026-11-27")]
    [InlineData("2026-01-01", "hôm qua", "2025-12-31", "2025-12-31")]
    [InlineData("2026-12-31", "ngày mai", "2027-01-01", "2027-01-01")]
    [InlineData("2026-12-31", "ngày kia", "2027-01-02", "2027-01-02")]
    [InlineData("2026-11-30", "sáng mai", "2026-12-01", "2026-12-01")]
    [InlineData("2026-11-28", "thứ Hai", "2026-11-30", "2026-11-30")]
    [InlineData("2026-11-28", "thứ Ba", "2026-12-01", "2026-12-01")]
    [InlineData("2026-11-28", "thứ Tư", "2026-11-25", "2026-11-25")]
    [InlineData("2026-11-28", "thứ Năm", "2026-11-26", "2026-11-26")]
    [InlineData("2026-11-28", "thứ Sáu", "2026-11-27", "2026-11-27")]
    [InlineData("2026-11-28", "thứ Bảy", "2026-11-28", "2026-11-28")]
    [InlineData("2026-11-28", "Chủ nhật", "2026-11-29", "2026-11-29")]
    [InlineData("2026-11-28", "thứ 2", "2026-11-30", "2026-11-30")]
    [InlineData("2026-11-28", "tuần này", "2026-11-23", "2026-11-29")]
    [InlineData("2026-11-28", "tuần trước", "2026-11-16", "2026-11-22")]
    [InlineData("2026-11-28", "tuần sau", "2026-11-30", "2026-12-06")]
    [InlineData("2026-01-01", "tuần này", "2025-12-29", "2026-01-04")]
    [InlineData("2026-01-01", "tuần trước", "2025-12-22", "2025-12-28")]
    [InlineData("2026-11-28", "tháng này", "2026-11-01", "2026-11-28")]
    [InlineData("2026-11-01", "tháng này", "2026-11-01", "2026-11-01")]
    [InlineData("2026-01-01", "tháng trước", "2025-12-01", "2025-12-31")]
    [InlineData("2024-03-01", "tháng trước", "2024-02-01", "2024-02-29")]
    [InlineData("2026-11-28", "tháng 11", "2026-11-01", "2026-11-28")]
    [InlineData("2026-12-01", "tháng 11", "2026-11-01", "2026-11-30")]
    [InlineData("2026-11-28", "tháng 2/2024", "2024-02-01", "2024-02-29")]
    [InlineData("2026-11-28", "ngày 26/11", "2026-11-26", "2026-11-26")]
    [InlineData("2026-11-28", "26/11/2025", "2025-11-26", "2025-11-26")]
    [InlineData("2026-11-28", "2025-11-26", "2025-11-26", "2025-11-26")]
    [InlineData("2026-11-28", "từ 1/11 đến 28/11/2026", "2026-11-01", "2026-11-28")]
    [InlineData("2027-01-03", "từ 30/12 đến 2/1/2027", "2026-12-30", "2027-01-02")]
    [InlineData("2027-01-03", "từ 30/12/2026 đến 2/1", "2026-12-30", "2027-01-02")]
    [InlineData("2026-11-28", "từ hôm qua đến ngày mai", "2026-11-27", "2026-11-29")]
    [InlineData("2026-01-02", "trong 30 ngày qua", "2025-12-04", "2026-01-02")]
    public void Understands_vietnamese_dates(string today, string input, string from, string to, bool defaulted = false)
    {
        var result = Assert.IsType<StaffCopilotPeriod>(StaffCopilotPeriod.Parse(input, DateOnly.Parse(today)));
        Assert.Equal(DateOnly.Parse(from), result.From);
        Assert.Equal(DateOnly.Parse(to), result.To);
        Assert.Equal(defaulted, result.IsDefault);
    }

    [Theory]
    [InlineData("29/2/2026")]
    [InlineData("31/11")]
    [InlineData("tháng 13")]
    [InlineData("từ 28/11 đến 26/11/2026")]
    [InlineData("từ 1/1/2020 đến 28/11/2026")]
    [InlineData("ngày 42")]
    [InlineData("quý 4")]
    [InlineData("0 ngày qua")]
    [InlineData("99999999999 ngày qua")]
    [InlineData("hôm nay và ngày mai")]
    [InlineData("từ 26/11 đến ngày 42")]
    public void Invalid_or_unsupported_dates_never_become_today(string input)
    {
        Assert.Null(StaffCopilotPeriod.Parse(input, new DateOnly(2026, 11, 28)));
    }
}
