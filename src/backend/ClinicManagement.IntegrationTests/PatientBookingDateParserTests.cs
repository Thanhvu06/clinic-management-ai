using ClinicManagement.Infrastructure.AI;
using ClinicManagement.Infrastructure.AI.ChatBooking;
using ClinicManagement.Infrastructure.Services;

namespace ClinicManagement.IntegrationTests;

/// <summary>"Now" is fixed at Wednesday 09/12/2026 09:00 in Vietnam; nothing depends on the day the tests run.</summary>
public class PatientBookingDateParserTests
{
    private static readonly DateTime Now = new(2026, 12, 9, 9, 0, 0);

    [Theory]
    [InlineData("đặt lịch ngày 30/02", "30/02")]
    [InlineData("dat lich ngay 31/04", "31/04")]
    [InlineData("đặt lịch 29/02/2027", "29/02/2027")]
    [InlineData("hẹn khám ngày 32/12", "32/12")]
    [InlineData("đặt lịch ngày 15/13", "15/13")]
    public void Nonexistent_dates_are_invalid(string message, string text)
    {
        var parsed = PatientBookingDateParser.Parse(message, Now);
        Assert.Equal(BookingDateStatus.Invalid, parsed.Status);
        Assert.Equal(text, parsed.InvalidText);
    }

    [Theory]
    [InlineData("đặt lịch hôm qua lúc 8h", "2026-12-08")]
    [InlineData("dat lich hom qua", "2026-12-08")]
    [InlineData("đặt lịch 01/12/2026", "2026-12-01")]
    [InlineData("đặt lịch ngày 05/12", "2026-12-05")]
    [InlineData("đặt lịch thứ 2 tuần này", "2026-12-07")]
    [InlineData("đặt lịch hôm kia", "2026-12-07")]
    public void Past_days_are_past(string message, string date)
    {
        var parsed = PatientBookingDateParser.Parse(message, Now);
        Assert.Equal(BookingDateStatus.Past, parsed.Status);
        Assert.Equal(DateOnly.Parse(date), parsed.Date);
        Assert.False(parsed.PastTime);
    }

    [Theory]
    [InlineData("đặt lịch hôm nay lúc 7h")]
    [InlineData("đặt lịch hôm nay 8:30")]
    [InlineData("dat lich hom nay luc 9h")]
    public void A_time_already_passed_today_is_past(string message)
    {
        var parsed = PatientBookingDateParser.Parse(message, Now);
        Assert.Equal(BookingDateStatus.Past, parsed.Status);
        Assert.True(parsed.PastTime);
    }

    [Fact]
    public void A_part_of_day_that_has_ended_today_is_past()
    {
        var parsed = PatientBookingDateParser.Parse("đặt lịch sáng nay", Now.Date.AddHours(13));
        Assert.Equal(BookingDateStatus.Past, parsed.Status);
        Assert.True(parsed.PastTime);
    }

    [Theory]
    [InlineData("đặt lịch hôm nay lúc 15h", "2026-12-09")]
    [InlineData("đặt lịch sáng nay", "2026-12-09")]
    [InlineData("đặt lịch mai", "2026-12-10")]
    [InlineData("đặt lịch ngày mai", "2026-12-10")]
    [InlineData("dat lich ngay mai", "2026-12-10")]
    [InlineData("đặt lịch mốt", "2026-12-11")]
    [InlineData("đặt lịch ngày kia", "2026-12-11")]
    [InlineData("đặt lịch thứ 2 tuần sau", "2026-12-14")]
    [InlineData("dat lich thu 2 tuan sau", "2026-12-14")]
    [InlineData("đặt lịch thứ hai tuần sau", "2026-12-14")]
    [InlineData("đặt lịch t2 tuần tới", "2026-12-14")]
    [InlineData("đặt lịch thứ 6 tuần này", "2026-12-11")]
    [InlineData("đặt lịch thứ 4", "2026-12-16")]
    [InlineData("đặt lịch thứ 5", "2026-12-10")]
    [InlineData("đặt lịch chủ nhật", "2026-12-13")]
    [InlineData("đặt lịch CN tuần sau", "2026-12-20")]
    [InlineData("đặt lịch cuối tuần", "2026-12-12")]
    [InlineData("dat lich cuoi tuan sau", "2026-12-19")]
    [InlineData("đặt lịch 15/12", "2026-12-15")]
    [InlineData("đặt lịch 15/12/2026", "2026-12-15")]
    [InlineData("đặt lịch 15-12-2026", "2026-12-15")]
    [InlineData("đặt lịch ngày 20", "2026-12-20")]
    [InlineData("đặt lịch ngày 22 tháng 12", "2026-12-22")]
    public void Relative_and_numeric_days_inside_the_window_are_valid(string message, string date)
    {
        var parsed = PatientBookingDateParser.Parse(message, Now);
        Assert.Equal(BookingDateStatus.Valid, parsed.Status);
        Assert.Equal(DateOnly.Parse(date), parsed.Date);
    }

    [Theory]
    [InlineData("đặt lịch 25/12", "2026-12-25")]
    [InlineData("đặt lịch ngày 10/03/2027", "2027-03-10")]
    [InlineData("đặt lịch ngày 15 tháng 1", "2027-01-15")]
    [InlineData("đặt lịch ngày 5", "2027-01-05")]
    public void Days_beyond_fourteen_days_are_too_far(string message, string date)
    {
        var parsed = PatientBookingDateParser.Parse(message, Now);
        Assert.Equal(BookingDateStatus.TooFar, parsed.Status);
        Assert.Equal(DateOnly.Parse(date), parsed.Date);
    }

    [Theory]
    [InlineData("buổi chiều", BookingDayPart.Afternoon, null)]
    [InlineData("buoi chieu", BookingDayPart.Afternoon, null)]
    [InlineData("sáng", BookingDayPart.Morning, null)]
    [InlineData("buổi tối", BookingDayPart.Evening, null)]
    [InlineData("8h30 sáng", BookingDayPart.Morning, "08:30")]
    [InlineData("2 giờ chiều", BookingDayPart.Afternoon, "14:00")]
    [InlineData("14:30", BookingDayPart.Afternoon, "14:30")]
    [InlineData("9 giờ rưỡi", BookingDayPart.Morning, "09:30")]
    public void Parts_of_day_and_times_carry_no_date(string message, BookingDayPart part, string? time)
    {
        var parsed = PatientBookingDateParser.Parse(message, Now);
        Assert.Equal(BookingDateStatus.None, parsed.Status);
        Assert.Equal(part, parsed.Part);
        Assert.Equal(time is null ? null : TimeOnly.Parse(time), parsed.Time);
    }

    [Theory]
    [InlineData("lịch sớm nhất")]
    [InlineData("đặt lịch gần nhất có thể")]
    [InlineData("cang som cang tot")]
    public void Earliest_is_recognised(string message) => Assert.True(PatientBookingDateParser.Parse(message, Now).Earliest);

    [Theory]
    [InlineData("đặt lịch với bác sĩ Mai")]
    [InlineData("tôi muốn đặt lịch khám")]
    public void Names_and_plain_requests_carry_no_day(string message) =>
        Assert.Equal(BookingDateStatus.None, PatientBookingDateParser.Parse(message, Now).Status);

    [Fact]
    public void Tomorrow_follows_the_Vietnam_day_not_the_UTC_day()
    {
        var vietnamNow = new DateTimeProvider().ConvertUtcToVietnam(new DateTime(2026, 12, 9, 18, 0, 0, DateTimeKind.Utc));
        var parsed = PatientBookingDateParser.Parse("đặt lịch ngày mai", vietnamNow);
        Assert.Equal(new DateOnly(2026, 12, 11), parsed.Date);
    }

    [Theory]
    [InlineData("đổi lịch sang thứ 2 tuần sau", true)]
    [InlineData("dời lịch sang ngày mai", true)]
    [InlineData("chuyển lịch qua chiều mai", true)]
    [InlineData("đặt lịch chuyên khoa nhi ngày mai", false)]
    [InlineData("đặt lịch thứ 2 tuần sau", false)]
    public void Change_words_are_told_apart_from_new_bookings(string message, bool change) =>
        Assert.Equal(change, PatientChatBookingIntent.IsChange(message));

    [Theory]
    [InlineData("hủy lịch ngày mai")]
    [InlineData("xem lịch hẹn của tôi ngày mai")]
    [InlineData("đặt lại lịch LH0123")]
    public void Cancellations_and_existing_appointments_leave_the_new_booking_flow(string message) =>
        Assert.True(PatientChatBookingIntent.IsCancelOrExisting(message));

    [Theory]
    [InlineData("bác sĩ nào cũng được")]
    [InlineData("bac si nao cung duoc")]
    [InlineData("bs nào cũng được")]
    public void Any_doctor_answers(string message) => Assert.True(PatientChatBookingIntent.WantsAnyDoctor(message));

    [Theory]
    [InlineData("khoa nào cũng được")]
    [InlineData("khám tổng quát")]
    public void Any_specialty_answers(string message) => Assert.True(PatientChatBookingIntent.WantsAnySpecialty(message));

    [Theory]
    [InlineData("thôi không đặt nữa")]
    [InlineData("thôi")]
    public void Stop_phrases(string message) => Assert.True(PatientChatBookingIntent.WantsToStop(message));
}
