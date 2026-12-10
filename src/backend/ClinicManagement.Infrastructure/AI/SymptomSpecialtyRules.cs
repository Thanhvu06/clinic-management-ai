using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using ClinicManagement.Application.AI.DTOs;
using ClinicManagement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ClinicManagement.Infrastructure.AI;

public static class SymptomSpecialtyRules
{
    private sealed record KeywordPattern(string Label, Regex Accented, Regex Plain)
    {
        public static KeywordPattern Create(string keyword)
        {
            var label = keyword.TrimStart('^');
            var anchored = keyword.StartsWith('^');
            var parts = label.Split(" ... ");
            return new KeywordPattern(label, Build(parts.Select(NormalizeAccented), anchored), Build(parts.Select(Normalize), anchored));
        }

        private static Regex Build(IEnumerable<string> parts, bool anchored) =>
            new((anchored ? "^" : "(?<![^ ])") + string.Join("(?: [^ ]+){0,2} ", parts.Select(Regex.Escape)) + "(?![^ ])",
                RegexOptions.CultureInvariant | RegexOptions.Compiled);
    }

    private sealed record ClauseSet(bool Accented, string[] Texts);

    private sealed record Rule(string Code, params string[] Keywords)
    {
        public KeywordPattern[] Patterns { get; } = Keywords.Select(KeywordPattern.Create).ToArray();
    }

    private static readonly Rule[] Rules =
    [
        new("SP02", "con tôi", "con em", "con bé", "em bé", "cháu bé", "bé nhà tôi", "^bé", "trẻ em", "trẻ nhỏ", "trẻ sơ sinh", "sơ sinh"),
        new("SP03", "trễ kinh", "chậm kinh", "rối loạn kinh", "đau bụng kinh", "mang thai", "thai kỳ", "khám thai", "khí hư", "ra huyết", "có thai"),
        new("SP04", "nổi mẩn", "mẩn ngứa", "ngứa", "nổi ban", "phát ban", "mụn", "chàm", "viêm da", "rụng tóc", "nấm da", "mề đay"),
        new("SP05", "ù tai", "nghe kém", "đau tai", "nghẹt mũi", "viêm xoang", "đau họng", "viêm họng", "viêm amidan", "chảy máu cam", "ho ... đau họng"),
        new("SP06", "hồi hộp", "đánh trống ngực", "tim đập nhanh", "tim ... đập nhanh", "loạn nhịp", "huyết áp", "tăng huyết áp", "khó thở khi gắng sức"),
        new("SP07", "đau khớp", "đau gối", "đầu gối ... đau", "đau ... đầu gối", "khớp gối", "đau lưng", "đau vai", "sưng khớp", "cứng khớp", "loãng xương", "cổ vai gáy", "thoát vị", "gout"),
        new("SP08", "đau đầu", "chóng mặt", "tê tay", "run tay", "đau nửa đầu", "tê bì", "mất ngủ", "động kinh"),
        new("SP09", "khát nhiều", "tiểu nhiều", "đường huyết", "đái tháo đường", "bướu cổ", "tuyến giáp", "tiểu đường", "mỡ máu", "cường giáp"),
        new("SP10", "mờ mắt", "đau mắt", "đỏ mắt", "mắt đỏ", "cộm mắt", "mắt cộm", "chảy nước mắt", "nhìn mờ", "ngứa mắt", "cận thị", "viễn thị", "loạn thị", "khô mắt",
            "mắt ... đỏ", "mắt ... ngứa", "mắt ... sưng", "mí ... sưng", "mắt ... cộm", "mắt ... khô", "mắt ... cay", "ghèn", "dử mắt", "mỏi mắt"),
        new("SP11", "ợ chua", "đầy bụng", "đau bụng", "ợ nóng", "tiêu chảy", "táo bón", "dạ dày", "trào ngược", "đi ngoài", "ngộ độc thực phẩm nhẹ"),
        new("SP01", "mệt mỏi", "sốt nhẹ", "sốt", "khám tổng quát", "mệt kéo dài", "ho", "cảm cúm", "khám sức khỏe", "sức khỏe tổng quát", "khám sức khỏe ... tổng quát")
    ];

    private static readonly Rule[] ExpandedSymptoms =
    [
        new("SP01", "rã rời cả người", "rã rượi cả người", "mệt lử", "uể oải cả người", "khám sức khỏe định kỳ",
            "yếu sức", "kiệt sức", "đuối sức", "không còn sức", "chẳng còn ... sức", "ê ẩm", "nhức mỏi", "mình mẩy", "ớn lạnh",
            "hâm hấp", "mồ hôi ban đêm", "mồ hôi trộm", "sụt cân", "gầy sút", "khám tổng thể", "kiểm tra sức khỏe", "nổi hạch",
            "hạch cổ"),
        new("SP02", "nhóc ... tuổi", "thằng cu ... tuổi", "bé nhà em", "cháu ... tuổi", "bé ... tuổi", "trẻ ... tuổi",
            "tháng tuổi", "tiêm chủng", "chậm nói", "chậm lớn", "biếng ăn", "nôn trớ"),
        new("SP03", "có bầu", "chu kỳ ... thất thường", "chu kỳ ... đến sớm", "máu ... giữa kỳ kinh", "mãn kinh ... ra máu",
            "sau sinh", "sinh xong", "phụ khoa", "tránh thai", "kinh nguyệt", "kỳ kinh ... đau bụng", "cổ tử cung", "que thử",
            "hai vạch", "vùng kín"),
        new("SP04", "da ... bong tróc", "da ... bong vảy", "da ... sần ngứa", "nổi sẩn đỏ", "vết rám", "da ... rám",
            "quanh móng", "móng ... sùi", "móng ... dày", "nốt ruồi", "nám da", "bị nám", "tàn nhang", "sạm da", "lupus",
            "vảy nến", "lang ben", "hắc lào", "gàu", "nứt nẻ", "bong tróc", "tróc da", "rôm sảy"),
        new("SP05", "tai ... nghe tiếng ve", "tiếng ve ... tai", "tai ... bị ù", "mũi ... tắc một bên", "cuống họng ... đau", "giọng ... khàn",
            "khó nghe", "ngoáy tai", "trong tai", "tai ... chảy", "rát họng", "amidan", "mất giọng", "khàn tiếng", "hắt hơi",
            "chảy mũi", "viêm mũi", "ngủ ngáy", "ngáy to", "hạch ... tai",
            // The clinic has no dental department; teeth, gums and mouth go to ENT as the semantic index already does.
            "đau răng", "nhức răng", "ê răng", "sâu răng", "răng sâu", "răng khôn", "răng hàm", "chân răng", "răng bị sâu",
            "răng bị ê", "răng bị đau", "răng bị nhức", "răng lung lay", "răng bị lung lay", "ê buốt", "nướu", "sưng lợi",
            "viêm lợi", "lợi bị sưng", "hôi miệng", "loét miệng", "nhiệt miệng", "lở miệng"),
        new("SP06", "tim ... hụt ... nhịp", "tim ... nện mạnh", "tim ... đập dồn", "mạch lúc nhanh lúc chậm",
            "áp lực máu", "huyết áp ... cao", "huyết áp ... thấp", "huyết áp ... lên xuống", "cao huyết áp", "điện tim",
            "nhịp tim", "nhịp ... không đều", "phù ... chân", "nhồi máu", "kiểm tra tim", "tim đập chậm", "mạch chậm"),
        new("SP07", "gối ... nhức", "nhức ... gối", "gối ... nhói", "cứng ... đầu gối", "cổ tay ... đau", "đau ... cổ tay",
            "nhức ... bả vai", "lưng dưới ... ê", "cổ chân ... sưng", "bắp vai", "bả vai", "khớp vai", "vai phải", "vai trái",
            "gối ... sưng", "sưng ... gối", "gót chân", "bong gân", "trật khớp", "thoái hóa", "cổ gáy", "ngón chân cái", "gút",
            "cột sống", "lưng ... đau", "khớp ... đau"),
        new("SP08", "tê ... ngón tay", "tê ran ... ngón chân", "tay ... run", "bàn tay ... rung",
            "hay quên", "trí nhớ", "khó ngủ", "mất ngủ", "tê chân", "tê ... chân", "tê bì", "quay cuồng", "tiền đình",
            "nhức đầu", "nửa đầu", "chóng mặt", "^đầu đau", "^đầu nhức", "^đầu hơi đau", "^đầu hơi nhức"),
        new("SP09", "máy đo đường", "chỉ số ... tuyến giáp", "háo nước ... đi tiểu",
            "đường huyết ... cao", "theo dõi đường huyết", "suy giáp", "nhân giáp", "tiểu đêm", "khát nước", "tiểu đường"),
        new("SP10", "tròng mắt ... đỏ", "mắt ... tấy đỏ", "mí ... hơi phù", "mắt ... dính ... dử",
            "nhòe", "lẹo mắt", "mắt bị lẹo", "đo kính", "đeo kính", "thủy tinh thể", "nhức mắt", "đốm đen", "rin rít"),
        new("SP11", "bụng ... căng tức", "đi tiêu ... phân cứng", "đi cầu ... phân lỏng", "bụng ... sôi",
            "ợ lên", "ợ hơi", "đắng miệng", "bị trĩ", "bệnh trĩ", "nội soi", "quanh rốn", "khó tiêu", "đầy hơi", "bao tử",
            "thượng vị", "trào ngược")
    ];

    // The clinic has no urology department: a urinary complaint goes to a "Thận – Tiết niệu" specialty when one is active,
    // otherwise to Nội tổng quát, and is never dropped in favour of another rule's specialty.
    private static readonly Rule Urinary = new("SP01", "tiểu buốt", "tiểu rắt", "tiểu rát", "tiểu ra máu", "tiểu máu", "tiểu khó",
        "tiểu đau", "bí tiểu", "tiểu són", "són tiểu", "tiểu gấp", "tiểu không hết", "đau ... khi đi tiểu", "đi tiểu ... buốt",
        "đi tiểu ... rát", "đi tiểu ... đau", "buốt ... khi đi tiểu", "rát ... khi đi tiểu", "nước tiểu ... đục", "nước tiểu ... hôi",
        "nước tiểu ... đỏ", "nước tiểu ... có máu", "nước tiểu ... có bọt", "đái buốt", "đái rắt", "đái ra máu", "nhiễm trùng tiểu",
        "nhiễm trùng đường tiểu", "viêm đường tiết niệu", "viêm đường tiểu", "viêm bàng quang", "tiết niệu", "sỏi thận");

    private static IEnumerable<Rule> SymptomRules => Rules.Concat(ExpandedSymptoms).Append(Urinary);

    internal static bool HasExpandedSymptom(string message)
    {
        var clauses = Clauses(message);
        return ExpandedSymptoms.Append(Urinary).Any(rule => MatchedKeywords(rule, clauses).Length > 0);
    }

    private static readonly Rule[] NamedSpecialties =
    [
        new("SP01", "Nội tổng quát"), new("SP02", "Nhi", "Nhi khoa"), new("SP03", "Sản phụ khoa"),
        new("SP04", "Da liễu"), new("SP05", "Tai mũi họng"), new("SP06", "Tim mạch", "khám tim", "khoa tim", "bác sĩ tim", "bệnh tim"),
        new("SP07", "Cơ xương khớp"), new("SP08", "Thần kinh"), new("SP09", "Nội tiết"),
        new("SP10", "Nhãn khoa", "Mắt"), new("SP11", "Tiêu hóa")
    ];

    public static bool HasNamedSpecialty(string message) => NamedSpecialties.Any(rule => MatchedNamedKeywords(rule, message).Length > 0);

    private static string[] MatchedNamedKeywords(Rule rule, string message)
    {
        var actual = NormalizeAccented(message).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return rule.Keywords.Where(keyword =>
        {
            if (keyword == "Mắt" && actual.Length > 1 && !Regex.IsMatch(Normalize(message), @"\b(?:kham|dat lich|chuyen khoa)\b")) return false;
            var expected = NormalizeAccented(keyword).Split(' ');
            return Enumerable.Range(0, Math.Max(0, actual.Length - expected.Length + 1)).Any(start =>
                expected.Select((syllable, offset) => HasDiacritics(actual[start + offset])
                    ? actual[start + offset] == syllable : Normalize(actual[start + offset]) == Normalize(syllable)).All(match => match));
        }).ToArray();
    }

    internal static bool HasSymptom(string message)
    {
        var clauses = Clauses(message);
        return SymptomRules.SelectMany(rule => MatchedKeywords(rule, clauses)).Any(keyword =>
            keyword is not ("bé" or "con tôi" or "con em" or "con bé" or "em bé" or "cháu bé" or "bé nhà tôi" or
                "trẻ em" or "trẻ nhỏ" or "trẻ sơ sinh" or "sơ sinh" or "khám tổng quát" or "khám sức khỏe" or
                "sức khỏe tổng quát" or "khám sức khỏe ... tổng quát"));
    }

    public static bool RequiresClarification(bool unclear, string message)
    {
        var clauses = Clauses(message);
        return unclear && !SymptomRules.Any(rule => MatchedKeywords(rule, clauses).Length > 0) && !HasNamedSpecialty(message);
    }

    private static ClauseSet Clauses(string message)
    {
        var accented = HasDiacritics(message);
        var texts = Regex.Split(message, @"[,.;:!?()\r\n]+").Select(clause => accented ? NormalizeAccented(clause) : Normalize(clause)).Where(clause => clause.Length > 0).ToArray();
        return new ClauseSet(accented, texts);
    }

    private static string[] MatchedKeywords(Rule rule, ClauseSet clauses) =>
        rule.Patterns.Where(keyword =>
        {
            var pattern = clauses.Accented ? keyword.Accented : keyword.Plain;
            return clauses.Texts.Any(pattern.IsMatch);
        }).Select(keyword => keyword.Label).ToArray();

    private static bool HasDiacritics(string value) =>
        value.ToLowerInvariant().Normalize(NormalizationForm.FormD)
            .Any(character => character == 'đ' || CharUnicodeInfo.GetUnicodeCategory(character) == UnicodeCategory.NonSpacingMark);

    private static string NormalizeAccented(string value) =>
        Regex.Replace(value.ToLowerInvariant().Normalize(NormalizationForm.FormC), @"[^\p{L}\p{N}]+", " ").Trim();

    public static async Task<AiChatResponseDto> ApplyAsync(AppDbContext db, AiChatResponseDto response, string message, CancellationToken ct = default, bool namedOnly = false, bool replaceMessage = false)
    {
        var clauses = Clauses(message);
        var urinary = !namedOnly && MatchedKeywords(Urinary, clauses).Length > 0;
        var urinaryCode = urinary ? await UrinaryCodeAsync(db, ct) : Urinary.Code;
        var pool = namedOnly ? NamedSpecialties : Rules.Concat(ExpandedSymptoms).Append(Urinary with { Code = urinaryCode }).Concat(NamedSpecialties);
        var matches = pool.GroupBy(rule => rule.Code).Select((rules, index) => new
        {
            Code = rules.Key, Index = index, Keywords = rules.SelectMany(rule => NamedSpecialties.Contains(rule) ? MatchedNamedKeywords(rule, message) : MatchedKeywords(rule, clauses)).Distinct().ToArray(),
            IsNamed = NamedSpecialties.Any(rule => rule.Code == rules.Key && MatchedNamedKeywords(rule, message).Length > 0)
        }).Where(match => match.Keywords.Length > 0).ToList();
        var codes = matches.Select(match => match.Code).ToList();
        var specialties = await db.Specialties.AsNoTracking()
            .Where(s => s.IsActive && s.AiEnabled && codes.Contains(s.SpecialtyCode)).ToListAsync(ct);
        var eligible = matches.Where(match => specialties.Any(s => s.SpecialtyCode == match.Code)).ToList();
        if (eligible.Any(match => match.Code != "SP01"))
            eligible.RemoveAll(match => match.Code == "SP01" && !match.IsNamed && !(urinary && urinaryCode == "SP01"));
        var suggestions = eligible.OrderByDescending(match => match.IsNamed).ThenByDescending(match => match.Code == "SP02")
            .ThenByDescending(match => urinary && match.Code == urinaryCode)
            .ThenByDescending(match => match.Keywords.Max(keyword => keyword.Length)).ThenBy(match => match.Index)
            .Take(2).Select((match, index) =>
            {
                var specialty = specialties.Single(s => s.SpecialtyCode == match.Code);
                return new AiSpecialtySuggestionDto
                {
                    SpecialtyId = specialty.Id, SpecialtyCode = specialty.SpecialtyCode, SpecialtyName = specialty.Name,
                    Rank = index + 1, Reason = $"Gợi ý theo quy tắc; từ khóa khớp: {string.Join(", ", match.Keywords)}."
                };
            }).ToList();
        if (suggestions.Count == 0) return response;

        response.SpecialtySuggestions = suggestions;
        response.ManualSelectionRequired = false;
        var guidance = namedOnly
            ? $"Bạn có thể đặt lịch chuyên khoa {string.Join(", ", suggestions.Select(s => s.SpecialtyName))} bằng nút bên dưới. Chuyên khoa được xác định theo quy tắc tên bạn yêu cầu."
            : $"Dựa trên từ khóa triệu chứng bạn mô tả, bạn có thể khám: {string.Join(", ", suggestions.Select(s => s.SpecialtyName))}. Đây là gợi ý tham khảo, không phải chẩn đoán. Gợi ý này được tạo theo quy tắc từ khóa.";
        response.Message = replaceMessage || response.ProviderStatus == "Disabled" || string.IsNullOrWhiteSpace(response.Message) ? guidance : response.Message + "\n\n" + guidance;
        response.Reply = response.Message;
        response.Actions.InsertRange(0, suggestions.Select(suggestion => new AiActionDto
        {
            Id = $"act-rule-book-{suggestion.SpecialtyCode}", Type = AiActionTypes.StartBooking,
            Label = $"Đặt lịch {suggestion.SpecialtyName}", Description = suggestion.Reason,
            RequiresAuthentication = false, RequiresConfirmation = false, Style = "primary",
            Payload = new AiActionPayloadDto
            {
                SpecialtyId = suggestion.SpecialtyId, SpecialtyCode = suggestion.SpecialtyCode, SpecialtyName = suggestion.SpecialtyName,
                TargetUrl = $"{SafeRoutes.BookAppointment}?specialtyId={suggestion.SpecialtyId}"
            }
        }));
        return response;
    }

    private static async Task<string> UrinaryCodeAsync(AppDbContext db, CancellationToken ct) =>
        await db.Specialties.AsNoTracking()
            .Where(s => s.IsActive && s.AiEnabled && (s.Name.Contains("Tiết niệu") || s.Name.Contains("Thận")))
            .Select(s => s.SpecialtyCode).FirstOrDefaultAsync(ct) ?? Urinary.Code;

    private static string Normalize(string value)
    {
        var builder = new StringBuilder();
        foreach (var character in value.ToLowerInvariant().Normalize(NormalizationForm.FormD))
            if (CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark)
                builder.Append(character == 'đ' ? 'd' : character);
        return Regex.Replace(builder.ToString().Normalize(NormalizationForm.FormC), @"[^a-z0-9]+", " ").Trim();
    }
}
