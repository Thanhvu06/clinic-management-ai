using System.Text.RegularExpressions;
using ClinicManagement.Application.AI.Conversation;
using ClinicManagement.Application.AI.DTOs;
using ClinicManagement.Infrastructure.AI.Knowledge;

namespace ClinicManagement.Infrastructure.AI;

public partial class AiSpecialtyService
{
    private static readonly Regex AppointmentMention = new(
        @"\b(?:lich (?:hen|kham|cu|da)|(?:cuoc|gio|phieu|lan|buoi) hen|hen (?:cu|da|bac si)|(?:ca|luot|suat|buoi) kham|(?:ca|suat|luot|buoi) da (?:dat|giu|chot))\b",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);
    private static readonly Regex MoveAppointment = new(
        @"\b(?:(?:doi|lui|sua|chuyen|dich|day) (?:lich|ca|buoi|ngay|gio|hen|khung|lai|qua|sang)|chon (?:ngay|gio) khac)\b",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);
    private static readonly Regex CancelAppointment = new(
        @"\b(?:huy|rut|go|xoa|thoi|tra lai|bo (?:hen|lich|suat|ca|buoi|cuoc|han))\b",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);
    private static readonly Regex NegativeAppointment = new(
        @"\b(?:khong (?:muon |can )?|dung )(?:huy|rut|go|xoa|doi|lui|sua|chuyen|dich|day|bo)\b",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);
    private static readonly Regex AppointmentRead = new(
        @"\b(?:xem|coi|mo|tra|kiem tra|nhac (?:gio|minh)|quen (?:gio|ngay)|dang cho duyet|tu luc nao|hom nao|bao gio)\b",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);
    private static readonly Regex NewBooking = new(
        @"\b(?:xin|muon|dang ky|giu|lay|xep|tao|ghi danh|dat hen)\b.{0,42}\b(?:lich|hen|cho|suat|luot|gio|ca)\b",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);
    private static readonly Regex Clinic = new(
        @"\b(?:kham|phong mach|cliniccare|co so|bac si|quay tiep nhan|le tan)\b",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);
    private static readonly Regex Facility = new(
        @"\b(?:phong kham|phong mach|noi kham|cho kham|cliniccare|co so|quay tiep nhan|le tan|ben minh|ben ban)\b",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);
    private static readonly Regex ClinicLocationOrHours = new(
        @"\b(?:dia chi|dia diem|vi tri|nam o (?:quan|dau)|nam duong|so (?:may|nha)|den duong|mo cua|dong cua|gio lam viec|hoat dong den|khung gio tiep nhan|nghi trua)\b",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);
    private static readonly Regex ClinicFee = new(
        @"\b(?:tien cong kham|muc thu|muc phi|tien kham|may dong|phai tra muc|bao gia|bao nhieu tien|bang gia|tinh bao nhieu|tinh phi)\b",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);
    private static readonly Regex CareDescription = new(
        @"\b(?:trieu chung|kho chiu|dau|te|run|nhoi|met|u oai|sot|ho|ngua|noi|sung|nhuc|cung|chay|hong|khat|tieu|tre|kinh|moi|rat|cay|mat mo|mat bi|bong|roi loan|huyet ap|dap|xuat huyet|keo dai|khong khoe|da kho)\b",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private static readonly Regex OwnRecordQuestion = new(
        @"\b(?:cua (?:toi|minh|em|tui)|tai khoan|cho (?:toi|minh|em|tui)|mo|da (?:co|cap|ky|luu|phat hanh)|xem|coi)\b",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);
    private static readonly (Regex Pattern, string Tool)[] RecordAliases =
    [
        (new(@"\b(?:phieu ke (?:toa|thuoc)|bac si (?:da )?(?:ke|ghi|viet)|toa (?:bac si|da nhan|da cap)|don da phat hanh|cac thuoc bac si)\b", RegexOptions.CultureInvariant),
            "patient.get_my_prescriptions"),
        (new(@"\b(?:chung tu (?:thu phi|thanh toan)|phieu (?:tinh tien|tien)|bien nhan|ho so thu phi)\b", RegexOptions.CultureInvariant),
            "patient.get_my_bills"),
        (new(@"\b(?:phieu (?:can lam sang|doc phim)|(?:ban|phieu) (?:tra|doc) (?:chi so|ket qua)|bao cao cua phong xet nghiem|ket qua (?:can lam sang|chup|sieu am))\b", RegexOptions.CultureInvariant),
            "patient.get_my_diagnostic_results")
    ];

    private static readonly Regex GuidanceQuestion = new(
        @"(?:cach|huong dan|lam sao|lam the nao|nhu the nao|nhu nao|quy trinh|thu tuc|nghia la gi|tai sao|vi sao|bao lau)",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    // A request to see the patient's own appointments or records goes to their data, not to the clinic handbook.
    private static bool IsOwnReadRequest(string message)
    {
        var text = AiTextNormalizer.NormalizeForComparison(message);
        if (GuidanceQuestion.IsMatch(text) || SymptomSpecialtyRules.HasSymptom(message)) return false;
        return AppointmentMention.IsMatch(text) && AppointmentRead.IsMatch(text) && !NegativeAppointment.IsMatch(text) &&
            !MoveAppointment.IsMatch(text) && !CancelAppointment.IsMatch(text) ||
            OwnRecordQuestion.IsMatch(text) && RecordAliases.Any(alias => alias.Pattern.IsMatch(text));
    }

    private async Task<AiChatResponseDto?> ResolvePatientIntentHintsAsync(AiChatRequestDto request, string message,
        string text, int version, CancellationToken ct)
    {
        var symptoms = SymptomSpecialtyRules.HasSymptom(message);
        if (AppointmentMention.IsMatch(text) && !NegativeAppointment.IsMatch(text) && !IsNewBookingOnly(message))
        {
            if (MoveAppointment.IsMatch(text))
                return await ResolveAppointmentChangeAsync(request, text, "reschedule", version, ct);
            if (CancelAppointment.IsMatch(text))
                return await ResolveAppointmentCancelAsync(request, ReadAppointmentCancelTarget(message), version, ct);
            if (!symptoms && AppointmentRead.IsMatch(text))
                return await HandleViewAppointmentsAsync(request, version, ct);
        }

        if (OwnRecordQuestion.IsMatch(text) && RecordAliases.FirstOrDefault(alias => alias.Pattern.IsMatch(text)).Tool is { } tool)
        {
            var record = PatientRecordTopics.Single(topic => topic.Read.Tool == tool).Read;
            return await ResolveSemanticPatientReadAsync(request, record, text, version, ct);
        }

        if (symptoms) return null;
        if (Facility.IsMatch(text) && ClinicLocationOrHours.IsMatch(text))
            return await HandleFacilityInquiryAsync(request, message, version, ct);
        if (!Clinic.IsMatch(text)) return null;
        if (ClinicFee.IsMatch(text))
            return await HandlePricingInquiryAsync(request, message, version, ct);
        if (NewBooking.IsMatch(text) && !AppointmentMention.IsMatch(text) && !SymptomSpecialtyRules.HasNamedSpecialty(message))
            return SemanticBooking(version);
        return null;
    }
}
