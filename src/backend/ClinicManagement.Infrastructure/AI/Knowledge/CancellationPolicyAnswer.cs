using System.Text.RegularExpressions;
using ClinicManagement.Application.AI.Knowledge;

namespace ClinicManagement.Infrastructure.AI.Knowledge;

/// <summary>
/// Answers questions about cancelling ("hủy hẹn trước mấy tiếng", "hủy lịch có mất phí không") from the
/// appointments document. A command such as "hủy lịch hẹn ngày mai của tôi" has none of these cues and keeps
/// the cancellation flow. The document states no cancellation fee and no minimum notice, so neither is invented.
/// A pending appointment is cancelled at once; a confirmed one still needs reception approval. A question about the rule
/// ("tới trễ có bị hủy lịch không", "lịch đã xác nhận có được đổi không") is answered too, but a request with a request
/// word, a code or a day ("tôi muốn hủy lịch, được không") still opens the flow.
/// </summary>
public static class CancellationPolicyAnswer
{
    private const string DocumentTitle = "Đặt, đổi, hủy lịch và vắng mặt";
    public static readonly KnowledgeSource RequestSource = new("appointments", DocumentTitle, "Gửi yêu cầu đổi hoặc hủy");
    public static readonly KnowledgeSource DeadlineSource = new("appointments", DocumentTitle, "Hạn xử lý và hạn chế online");

    private static readonly Regex Cancel = new(@"\bhuy\b", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex NotCancel = new(@"\b(?:khong (?:muon )?|dung )huy\b", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex Timing = new(
        @"\b(?:truoc (?:may|bao nhieu|bn) (?:tieng|gio|ngay|phut)|truoc bao lau|truoc bao nhieu lau|sat gio|gan gio|muon nhat|cham nhat)\b",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex Fee = new(
        @"\b(?:phi|mat tien|ton tien|tra tien|bi phat|phat tien|tru tien|hoan tien|mat coc|tien coc)\b",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex Consequence = new(
        @"\b(?:co sao|khong sao|thi sao|bi gi|anh huong|quy dinh|chinh sach)\b",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private const string Verb = @"(?:huy|doi|doi lai|chuyen|lui)";
    private const string Object = @"(?: lich| hen| lich hen| lich kham| ngay| gio)?";
    private const string No = @"(?:khong|ko|k|hong|hok|chua|ha|a|nhi)";
    private static readonly Regex PolicyAsk = new(
        $@"\b(?:bi|duoc|the) {Verb}{Object} {No}\b|\b{Verb}{Object} (?:co )?(?:duoc|bi) {No}\b|" +
        @"\b(?:huy|doi(?: lai)? (?:lich|hen|gio|ngay))(?: \w+){0,3} (?:co )?(?:mat|ton|bi tinh|tinh|bi phat) (?:phi|tien)\b",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);
    // "tới muộn" and "tôi muốn" fold to the same "toi muon", so only a want right before the verb makes a request.
    private static readonly Regex Request = new(
        $@"\b(?:muon|can|xin|nho|giup|dum|lam on) (?:\w+ )?{Verb}\b|\b(?:giup|dum|ho) (?:toi|minh|em|tui)\b|" +
        @"\b(?:apt|lh) ?\d|\b\d{1,2} ?[/-] ?\d{1,2}\b|\b(?:ngay mai|hom nay|tuan sau|thu (?:hai|ba|tu|nam|sau|bay|\d))\b",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex Change = new(
        @"\b(?:doi(?: lai)? (?:lich|hen|gio|ngay)|(?:bi|duoc|the) doi|doi (?:duoc|bi)|chuyen lich|lui lich)\b",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex Late = new(
        @"\b(?:tre|den muon|toi muon(?= (?:co|thi|mot|vai|may|bao|hon|qua|\d))|qua gio|lo gio|vang mat|khong den|khong toi)\b",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);
    public static readonly KnowledgeSource LateSource = new("appointments", DocumentTitle, "Đến trễ và vắng mặt");

    public static bool IsQuestion(string message)
    {
        var plain = KnowledgeText.Normalize(message);
        if (Cancel.IsMatch(plain) && !NotCancel.IsMatch(plain) &&
            (Timing.IsMatch(plain) || Fee.IsMatch(plain) || Consequence.IsMatch(plain)))
            return true;
        return PolicyAsk.IsMatch(plain) && !NotCancel.IsMatch(plain) && !Request.IsMatch(plain);
    }

    public static string Compose(string message)
    {
        var plain = KnowledgeText.Normalize(message);
        var cancel = Cancel.IsMatch(plain);
        var change = Change.IsMatch(plain);
        var parts = new List<string>();
        if (Fee.IsMatch(plain))
            parts.Add(cancel
                ? "Tài liệu quy định của ClinicCare về đặt, đổi, hủy lịch không nêu khoản phí hay tiền phạt nào khi hủy lịch; nếu cần xác nhận về chi phí hoặc khoản đã thanh toán, vui lòng liên hệ lễ tân."
                : "Tài liệu quy định của ClinicCare về đặt, đổi, hủy lịch không nêu khoản phí hay tiền phạt nào khi đổi lịch; nếu cần xác nhận về chi phí hoặc khoản đã thanh toán, vui lòng liên hệ lễ tân.");
        if (Late.IsMatch(plain))
            parts.Add("Đến trễ dưới 30 phút sau giờ bắt đầu, bạn vẫn đến quầy tiếp nhận bình thường; quá 30 phút mà chưa được tiếp nhận, lịch có thể chuyển Vắng mặt. Lịch chưa được xác nhận khi đến giờ có thể bị hủy do quá hạn. Nếu biết sẽ trễ hoặc không đến được, hãy báo lễ tân sớm.");
        if (Timing.IsMatch(plain))
            parts.Add("Tài liệu không quy định phải hủy trước bao nhiêu giờ. Lịch còn Chờ xác nhận được hủy ngay trên website trước giờ bắt đầu; với lịch Đã xác nhận, yêu cầu hủy còn chờ tới giờ bắt đầu lịch gốc sẽ hết hạn xử lý, vì vậy hãy gửi yêu cầu càng sớm càng tốt trước giờ khám.");
        if (change)
            parts.Add("Cách đổi lịch: trong Lịch hẹn của tôi, chọn lịch còn cho phép thao tác, bấm Đổi lịch, chọn giờ mới và lý do rồi gửi yêu cầu dời lịch; yêu cầu chờ lễ tân xử lý. Với lịch Đã xác nhận, yêu cầu đổi còn chờ tới giờ bắt đầu lịch gốc sẽ hết hạn xử lý.");
        if (cancel || !change)
        {
            parts.Add("Cách hủy: trong Lịch hẹn của tôi, chọn lịch còn cho phép thao tác, bấm Hủy lịch và nhập lý do. Lịch còn Chờ xác nhận được hủy ngay và giải phóng khung giờ; lịch Đã xác nhận sẽ gửi yêu cầu hủy chờ lễ tân duyệt, chưa hủy ngay.");
            parts.Add("Hủy lịch khác với Vắng mặt: tạm khóa đặt lịch online chỉ tính các lịch bị ghi nhận Vắng mặt (không đến khám).");
        }
        parts.Add("Cần hỗ trợ thêm, vui lòng liên hệ lễ tân.");
        return string.Join(" ", parts);
    }

    public static IReadOnlyList<KnowledgeSource> SourcesFor(string message) =>
        Late.IsMatch(KnowledgeText.Normalize(message)) ? [RequestSource, DeadlineSource, LateSource] : Sources;

    public static IReadOnlyList<KnowledgeSource> Sources => [RequestSource, DeadlineSource];
}
