using System.Text.RegularExpressions;
using ClinicManagement.Application.AI.Conversation;

namespace ClinicManagement.Infrastructure.AI.ChatBooking;

/// <summary>Word-level cues that separate a new booking from a change to an existing one, and the short answers a booking step accepts.</summary>
public static class PatientChatBookingIntent
{
    private const RegexOptions Options = RegexOptions.CultureInvariant;

    private static readonly Regex BookingVerb = new(
        @"\b(?:dat lich(?: hen| kham)?|dat kham|dat hen|dang ky (?:kham|lich)|dang ki (?:kham|lich)|hen kham|book lich|book kham|lay lich kham|xep lich kham|muon kham)\b", Options);
    // "chuyên khoa" folds to "chuyen khoa", so moving a booking needs a booking word right after the verb.
    private static readonly Regex Change = new(
        @"\b(?:doi|doi lai|chuyen|lui|hoan|thay doi|dich) (?:lai )?(?:lich|hen|cuoc hen|sang|qua|ngay|gio|buoi|thanh)\b|\breschedule\b", Options);
    private static readonly Regex Cancel = new(@"\b(?:huy|cancel)\b", Options);
    private static readonly Regex ExistingAppointment = new(
        @"\b(?:lh ?\d{2,}|apt-[a-z0-9]+)\b|\b(?:lich|lich hen|lich kham|cuoc hen) (?:da dat|cu|hien tai|hien co|cua toi|cua minh|dang co|truoc do|vua dat|sap toi|do|nay|ay)\b", Options);
    private static readonly Regex AnyDoctor = new(@"\b(?:bac si|bac sy|bs|bsi) (?:nao|ai) (?:cung|cx) (?:duoc|dc|ok|on)\b|\bai (?:kham )?cung (?:duoc|dc)\b", Options);
    private static readonly Regex AnySpecialty = new(@"\b(?:khoa|chuyen khoa) nao (?:cung|cx) (?:duoc|dc|ok|on)\b|\bkham tong quat\b|\btong quat\b", Options);
    private static readonly Regex AnyPart = new(
        @"\b(?:buoi|gio|luc|khi|ngay) nao (?:cung|cx) (?:duoc|dc|ok|on)\b|\b(?:sao|the nao) (?:cung|cx) (?:duoc|dc)\b|^(?:tuy|tuy ban|gi cung duoc|cai nao cung duoc)$", Options);
    private static readonly Regex Stop = new(@"^(?:thoi|thoi khong dat nua|khong dat nua|thoi khoi|dung lai|khong can nua|thoi khong can)(?: nhe| nha| a)?$", Options);
    private static readonly Regex InternalMedicine = new(@"\b(?:khoa noi|kham noi|noi khoa|bac si noi)\b(?! tiet)", Options);

    public static bool HasBookingVerb(string? message) => BookingVerb.IsMatch(Plain(message));

    /// <summary>Moving a booking; outside a booking in progress it means an appointment that already exists.</summary>
    public static bool IsChange(string? message) => Change.IsMatch(Plain(message));

    /// <summary>A cancellation or a reference to an appointment that already exists always goes to the existing flows.</summary>
    public static bool IsCancelOrExisting(string? message)
    {
        var text = Plain(message);
        return Cancel.IsMatch(text) || ExistingAppointment.IsMatch(text);
    }

    public static bool WantsAnyDoctor(string? message) => AnyDoctor.IsMatch(Plain(message));
    public static bool WantsAnySpecialty(string? message) => AnySpecialty.IsMatch(Plain(message));
    public static bool WantsAnyPart(string? message) => AnyPart.IsMatch(Plain(message));
    public static bool WantsToStop(string? message) => Stop.IsMatch(Plain(message).TrimEnd('.', '!', ' '));
    public static bool NamesInternalMedicine(string? message) => InternalMedicine.IsMatch(Plain(message));

    private static string Plain(string? message) =>
        Regex.Replace(Regex.Replace(AiTextNormalizer.NormalizeForComparison(message), @"[^a-z0-9/:\-\s]", " "), @"\s+", " ").Trim();
}
