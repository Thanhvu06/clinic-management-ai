using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using ClinicManagement.Application.AI.Tools;

namespace ClinicManagement.Application.AI.DTOs;

public class AiSuggestionRequestDto
{
    [Required]
    [MinLength(10)]
    [MaxLength(1000)]
    public string SymptomDescription { get; set; } = string.Empty;
}

public class AiSuggestionResponseDto
{
    public string Outcome { get; set; } = string.Empty;
    public string Disclaimer { get; set; } = "Gợi ý chỉ mang tính tham khảo, không thay thế chẩn đoán của bác sĩ.";
    public List<AiSpecialtySuggestionDto> Suggestions { get; set; } = new();
}

public class AiSpecialtySuggestionDto
{
    public long SpecialtyId { get; set; }
    public string SpecialtyCode { get; set; } = string.Empty;
    public string SpecialtyName { get; set; } = string.Empty;
    public int Rank { get; set; }
    public string Reason { get; set; } = string.Empty;
}

public class AiProviderSuggestionResult
{
    public string SpecialtyCode { get; set; } = string.Empty;
    public string Reason { get; set; } = string.Empty;
}

public class WhitelistItemDto
{
    public long Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
}

public class ChatMessageDto
{
    [Required]
    [RegularExpression("^(user|model)$", ErrorMessage = "Role chỉ được là user hoặc model")]
    public string Role { get; set; } = string.Empty; // "user" or "model"

    [Required]
    [MaxLength(500, ErrorMessage = "Nội dung tin nhắn vượt quá 500 ký tự.")]
    public string Content { get; set; } = string.Empty;
}

public static class AiActionTypes
{
    public const string ViewSpecialty = "ViewSpecialty";
    public const string ViewDoctors = "ViewDoctors";
    public const string ViewAvailableSlots = "ViewAvailableSlots";
    public const string StartBooking = "StartBooking";
    public const string SelectDoctor = "SelectDoctor";
    public const string SelectSlot = "SelectSlot";
    public const string ReviewBooking = "ReviewBooking";
    public const string ConfirmBooking = "ConfirmBooking";
    public const string ChangePreferredDate = "ChangePreferredDate";
    public const string ViewMyAppointments = "ViewMyAppointments";
    public const string OpenAppointmentDetail = "OpenAppointmentDetail";
    public const string RequestReschedule = "RequestReschedule";
    public const string RequestCancellation = "RequestCancellation";
    public const string ViewDiagnosticResults = "ViewDiagnosticResults";
    public const string ViewPrescriptions = "ViewPrescriptions";
    public const string ViewBills = "ViewBills";
    public const string ContactReception = "ContactReception";
    public const string ManualSpecialtySelection = "ManualSpecialtySelection";
    public const string CallEmergency = "CallEmergency";

    private static readonly HashSet<string> AllAllowed = new(StringComparer.OrdinalIgnoreCase)
    {
        ViewSpecialty, ViewDoctors, ViewAvailableSlots, StartBooking,
        SelectDoctor, SelectSlot, ReviewBooking, ConfirmBooking, ChangePreferredDate,
        ViewMyAppointments, OpenAppointmentDetail, RequestReschedule, RequestCancellation,
        ViewDiagnosticResults, ViewPrescriptions, ViewBills, ContactReception,
        ManualSpecialtySelection, CallEmergency
    };

    private static readonly HashSet<string> BookingActions = new(StringComparer.OrdinalIgnoreCase)
    {
        SelectDoctor, SelectSlot, ReviewBooking, ConfirmBooking, ChangePreferredDate
    };

    public static IReadOnlyCollection<string> All => AllAllowed;

    public static bool IsAllowed(string? actionType)
    {
        return !string.IsNullOrWhiteSpace(actionType) && AllAllowed.Contains(actionType);
    }

    public static bool IsBookingAction(string? actionType)
    {
        return !string.IsNullOrWhiteSpace(actionType) && BookingActions.Contains(actionType);
    }
}

/// <summary>
/// Conversational and operational intents recognized across frontend, backend, LLM, and intent classifier.
/// </summary>
public static class AiChatIntentTypes
{
    // 14 Canonical Conversational Intents
    public const string Greeting = "Greeting";
    public const string FacilityInquiry = "FacilityInquiry";
    public const string PricingInquiry = "PricingInquiry";
    public const string DoctorSearch = "DoctorSearch";
    public const string StartBooking = "StartBooking";
    public const string SelectDoctor = "SelectDoctor";
    public const string SelectSlot = "SelectSlot";
    public const string ProvideReason = "ProvideReason";
    public const string ReviewDraft = "ReviewDraft";
    public const string ConfirmBooking = "ConfirmBooking";
    public const string ModifyDraft = "ModifyDraft";
    public const string CancelDraft = "CancelDraft";
    public const string ViewAppointments = "ViewAppointments";
    public const string UnclearOrOutOfScope = "UnclearOrOutOfScope";

    // Operational Intents
    public const string FindEarliestAvailableSlot = "FindEarliestAvailableSlot";
    public const string SpecialtyRecommendation = "SpecialtyRecommendation";
    public const string FindDoctorForSymptom = "FindDoctorForSymptom";
    public const string EmergencyEscalation = "EmergencyEscalation";
    public const string PromptInjection = "PromptInjection";
    public const string Chitchat = "Chitchat";
    public const string Help = "Help";
    public const string ClarificationRequired = "ClarificationRequired";
    public const string QueueLookup = "QueueLookup";
    public const string PatientSummary = "PatientSummary";
    public const string DiagnosticLookup = "DiagnosticLookup";
    public const string PrescriptionLookup = "PrescriptionLookup";
    public const string PharmacyInventory = "PharmacyInventory";
    public const string AdminMetrics = "AdminMetrics";

    private static readonly HashSet<string> AllAllowed = new(StringComparer.OrdinalIgnoreCase)
    {
        Greeting,
        FacilityInquiry,
        PricingInquiry,
        DoctorSearch,
        StartBooking,
        SelectDoctor,
        SelectSlot,
        ProvideReason,
        ReviewDraft,
        ConfirmBooking,
        ModifyDraft,
        CancelDraft,
        ViewAppointments,
        UnclearOrOutOfScope,
        FindEarliestAvailableSlot,
        SpecialtyRecommendation,
        FindDoctorForSymptom,
        EmergencyEscalation,
        PromptInjection,
        Chitchat,
        Help,
        ClarificationRequired,
        QueueLookup,
        PatientSummary,
        DiagnosticLookup,
        PrescriptionLookup,
        PharmacyInventory,
        AdminMetrics
    };

    public static IReadOnlyCollection<string> All => AllAllowed;

    public static bool IsAllowed(string? intent)
    {
        return !string.IsNullOrWhiteSpace(intent) && AllAllowed.Contains(intent);
    }
}

public static class SafeRoutes
{
    public const string Invoices = "/patient/invoices";
    public const string Appointments = "/patient/appointments";
    public const string Prescriptions = "/patient/prescriptions";
    public const string DiagnosticResults = "/patient/diagnostic-results";
    public const string BookAppointment = "/patient/book";
    public const string Doctors = "/doctors";
    public const string Specialties = "/specialties";
    public const string Medicines = "/medicines";
    public const string EmergencyPhone = "tel:115";

    public static readonly HashSet<string> AllowedPrefixes = new(StringComparer.OrdinalIgnoreCase)
    {
        Invoices,
        Appointments,
        Prescriptions,
        DiagnosticResults,
        BookAppointment,
        Doctors,
        Specialties,
        Medicines,
        EmergencyPhone
    };

    public static bool IsSafeRoute(string? route)
    {
        if (string.IsNullOrWhiteSpace(route)) return false;
        var clean = route.Trim();
        if (clean == EmergencyPhone) return true;
        if (!clean.StartsWith('/')) return false;

        var path = clean.Split('?')[0].Split('#')[0];
        return AllowedPrefixes.Contains(path) ||
               (path.StartsWith("/specialties/") && long.TryParse(path["/specialties/".Length..], out _)) ||
               (path.StartsWith("/doctors/") && long.TryParse(path["/doctors/".Length..], out _)) ||
               (path.StartsWith("/patient/appointments/") && long.TryParse(path["/patient/appointments/".Length..], out _));
    }
}

public static class AiActionValidator
{
    private static readonly HashSet<string> DisallowedReasons = new(StringComparer.OrdinalIgnoreCase)
    {
        "chào", "xin chào", "chào bạn", "chào bác sĩ", "chào bs", "alo", "hello", "hi", "hey",
        "cảm ơn", "thanks", "thank you", "tạm biệt", "bye", "dạ", "vâng", "ok", "oke", "okay",
        "chốt", "chốt lịch", "chốt giúp tôi", "chốt lịch này", "đồng ý", "xác nhận", "xác nhận đặt lịch",
        "ok chốt", "tôi đồng ý", "ok tôi đồng ý", "đồng ý đặt", "hoàn tất", "hoàn tất đặt lịch",
        "chốt nhé", "xác nhận nhé", "chốt nha", "đồng ý nha",
        "hủy", "hủy đặt lịch", "hủy lịch", "hủy bản nháp", "hủy thao tác", "không đặt nữa",
        "bỏ qua", "thôi không đặt nữa", "thôi khỏi", "hủy bỏ", "không khám nữa",
        "người đầu", "giờ đầu"
    };

    public static bool IsValidBookingReason(string? reason)
    {
        var normalized = reason?.Trim();
        if (normalized is not { Length: >= 10 and <= 500 })
        {
            return false;
        }

        var lower = normalized.ToLowerInvariant();
        if (DisallowedReasons.Contains(lower) ||
            lower.StartsWith("chốt ") ||
            lower.StartsWith("ok chốt") ||
            lower.StartsWith("đồng ý ") ||
            lower.StartsWith("xác nhận ") ||
            lower.StartsWith("tôi chọn ") ||
            lower.StartsWith("chọn ") ||
            lower.StartsWith("hủy "))
        {
            return false;
        }

        if (System.Text.RegularExpressions.Regex.IsMatch(lower, @"[bcdfghjklmnpqrstvwxyz]{5,}"))
        {
            return false;
        }

        return true;
    }

    private static readonly HashSet<string> AuthRequiredActions = new(StringComparer.OrdinalIgnoreCase)
    {
        AiActionTypes.ConfirmBooking,
        AiActionTypes.ReviewBooking,
        AiActionTypes.ViewMyAppointments,
        AiActionTypes.OpenAppointmentDetail,
        AiActionTypes.RequestReschedule,
        AiActionTypes.RequestCancellation,
        AiActionTypes.ViewDiagnosticResults,
        AiActionTypes.ViewPrescriptions,
        AiActionTypes.ViewBills
    };

    public static bool Validate(AiActionDto? action, out string? error)
    {
        error = null;
        if (action == null)
        {
            error = "Action cannot be null.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(action.Type) || !AiActionTypes.IsAllowed(action.Type))
        {
            error = $"Action type '{action.Type}' is not in allowlist.";
            return false;
        }

        if (action.Payload == null)
        {
            error = "Action payload cannot be null.";
            return false;
        }

        if (!string.IsNullOrWhiteSpace(action.Payload.TargetUrl) && !SafeRoutes.IsSafeRoute(action.Payload.TargetUrl))
        {
            error = $"TargetUrl '{action.Payload.TargetUrl}' is not an allowlisted safe route.";
            return false;
        }

        if (AuthRequiredActions.Contains(action.Type) && !action.RequiresAuthentication)
        {
            error = $"Action type '{action.Type}' requires authentication.";
            return false;
        }

        if (action.DraftVersion.HasValue && action.DraftVersion.Value < 1)
        {
            error = "Action DraftVersion must be a positive integer >= 1.";
            return false;
        }

        if (action.Payload.DraftVersion.HasValue && action.Payload.DraftVersion.Value < 1)
        {
            error = "Payload DraftVersion must be a positive integer >= 1.";
            return false;
        }

        // Per-action specific payload validation
        switch (action.Type)
        {
            case AiActionTypes.SelectDoctor:
                if (!action.Payload.SpecialtyId.HasValue || action.Payload.SpecialtyId.Value <= 0)
                {
                    error = "SelectDoctor action requires a valid SpecialtyId.";
                    return false;
                }
                if (!action.Payload.DoctorId.HasValue || action.Payload.DoctorId.Value <= 0)
                {
                    error = "SelectDoctor action requires a valid DoctorId.";
                    return false;
                }
                break;

            case AiActionTypes.SelectSlot:
                if (!action.Payload.DoctorId.HasValue || action.Payload.DoctorId.Value <= 0)
                {
                    error = "SelectSlot action requires a valid DoctorId.";
                    return false;
                }
                if (!action.Payload.SlotId.HasValue || action.Payload.SlotId.Value <= 0)
                {
                    error = "SelectSlot action requires a valid SlotId.";
                    return false;
                }
                if (string.IsNullOrWhiteSpace(action.Payload.SlotDate) ||
                    string.IsNullOrWhiteSpace(action.Payload.StartTime) ||
                    string.IsNullOrWhiteSpace(action.Payload.EndTime))
                {
                    error = "SelectSlot action requires SlotDate, StartTime, and EndTime.";
                    return false;
                }
                break;

            case AiActionTypes.ConfirmBooking:
                if (!action.RequiresConfirmation)
                {
                    error = "ConfirmBooking action MUST require confirmation.";
                    return false;
                }
                if (!action.Payload.SpecialtyId.HasValue || action.Payload.SpecialtyId.Value <= 0 ||
                    !action.Payload.DoctorId.HasValue || action.Payload.DoctorId.Value <= 0 ||
                    !action.Payload.SlotId.HasValue || action.Payload.SlotId.Value <= 0 ||
                    string.IsNullOrWhiteSpace(action.Payload.SlotDate) ||
                    string.IsNullOrWhiteSpace(action.Payload.StartTime) ||
                    string.IsNullOrWhiteSpace(action.Payload.EndTime) ||
                    !IsValidBookingReason(action.Payload.Reason))
                {
                    error = "ConfirmBooking action requires valid specialty, doctor, slot, date/time, and a 10-500 character reason.";
                    return false;
                }
                break;

            case AiActionTypes.ReviewBooking:
                if (!action.Payload.SpecialtyId.HasValue || action.Payload.SpecialtyId.Value <= 0 ||
                    !action.Payload.DoctorId.HasValue || action.Payload.DoctorId.Value <= 0 ||
                    !action.Payload.SlotId.HasValue || action.Payload.SlotId.Value <= 0 ||
                    string.IsNullOrWhiteSpace(action.Payload.SlotDate) ||
                    string.IsNullOrWhiteSpace(action.Payload.StartTime) ||
                    string.IsNullOrWhiteSpace(action.Payload.EndTime) ||
                    !IsValidBookingReason(action.Payload.Reason))
                {
                    error = "ReviewBooking action requires valid specialty, doctor, slot, date/time, and a 10-500 character reason.";
                    return false;
                }
                break;

            case AiActionTypes.ChangePreferredDate:
                if (string.IsNullOrWhiteSpace(action.Payload.SlotDate))
                {
                    error = "ChangePreferredDate action requires a valid SlotDate.";
                    return false;
                }
                break;

            case AiActionTypes.OpenAppointmentDetail:
                if (!action.Payload.AppointmentId.HasValue || action.Payload.AppointmentId.Value <= 0)
                {
                    error = "OpenAppointmentDetail action requires a valid AppointmentId > 0.";
                    return false;
                }
                if (!string.IsNullOrWhiteSpace(action.Payload.TargetUrl))
                {
                    var cleanUrl = action.Payload.TargetUrl.Split('?')[0].Split('#')[0];
                    if (cleanUrl.StartsWith("/patient/appointments/"))
                    {
                        var idStr = cleanUrl["/patient/appointments/".Length..];
                        if (long.TryParse(idStr, out var parsedId) && parsedId != action.Payload.AppointmentId.Value)
                        {
                            error = "TargetUrl appointment ID does not match payload AppointmentId.";
                            return false;
                        }
                    }
                }
                break;

            case AiActionTypes.RequestReschedule:
                if (!action.RequiresConfirmation)
                {
                    error = "RequestReschedule action MUST require confirmation.";
                    return false;
                }
                if (!action.Payload.AppointmentId.HasValue || action.Payload.AppointmentId.Value <= 0)
                {
                    error = "RequestReschedule action requires a valid AppointmentId > 0.";
                    return false;
                }
                break;

            case AiActionTypes.RequestCancellation:
                if (!action.RequiresConfirmation)
                {
                    error = "RequestCancellation action MUST require confirmation.";
                    return false;
                }
                if (!action.Payload.AppointmentId.HasValue || action.Payload.AppointmentId.Value <= 0)
                {
                    error = "RequestCancellation action requires a valid AppointmentId > 0.";
                    return false;
                }
                break;

            case AiActionTypes.ViewSpecialty:
                if (action.Payload.SpecialtyId.HasValue && action.Payload.SpecialtyId.Value <= 0)
                {
                    error = "ViewSpecialty SpecialtyId must be > 0.";
                    return false;
                }
                break;

            case AiActionTypes.ViewDoctors:
                if (action.Payload.SpecialtyId.HasValue && action.Payload.SpecialtyId.Value <= 0)
                {
                    error = "ViewDoctors SpecialtyId must be > 0.";
                    return false;
                }
                break;

            case AiActionTypes.ViewAvailableSlots:
                if (!action.Payload.DoctorId.HasValue || action.Payload.DoctorId.Value <= 0)
                {
                    error = "ViewAvailableSlots requires a valid DoctorId > 0.";
                    return false;
                }
                break;

            case AiActionTypes.StartBooking:
                if (action.Payload.SpecialtyId.HasValue && action.Payload.SpecialtyId.Value <= 0)
                {
                    error = "StartBooking SpecialtyId must be > 0.";
                    return false;
                }
                break;

            case AiActionTypes.CallEmergency:
                if (action.Payload.TargetUrl != SafeRoutes.EmergencyPhone)
                {
                    error = $"CallEmergency action must route to '{SafeRoutes.EmergencyPhone}'.";
                    return false;
                }
                break;
        }

        return true;
    }
}

public class AiActionPayloadDto
{
    public long? FacilityId { get; set; }
    public long? SpecialtyId { get; set; }
    public string? SpecialtyCode { get; set; }
    public string? SpecialtyName { get; set; }
    public long? DoctorId { get; set; }
    public string? DoctorName { get; set; }
    public string? AcademicTitle { get; set; }
    public long? SlotId { get; set; }
    public string? SlotDate { get; set; } // YYYY-MM-DD
    public string? StartTime { get; set; } // HH:mm
    public string? EndTime { get; set; } // HH:mm
    public long? AppointmentId { get; set; }
    public string? AppointmentCode { get; set; }
    public string? Reason { get; set; }
    public string? TargetUrl { get; set; }
    public string? PhoneNumber { get; set; }
    public string? Address { get; set; }
    public string? FacilityName { get; set; }
    public int? DraftVersion { get; set; }
    public string? ConfirmationId { get; set; }
    public string? ContextSnapshotId { get; set; }
    public string? SessionId { get; set; }
    public string? DraftId { get; set; }
}

public class AiActionDto
{
    public string Id { get; set; } = string.Empty;
    public string Type { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string Style { get; set; } = "primary"; // primary, secondary, danger
    public bool RequiresAuthentication { get; set; }
    public bool RequiresConfirmation { get; set; }
    public int? DraftVersion { get; set; }
    public AiActionPayloadDto Payload { get; set; } = new();
}

public class AiBookingDraftDto
{
    public long? FacilityId { get; set; }
    public string? FacilityName { get; set; }
    public string? DraftId { get; set; }
    public string? SessionId { get; set; }
    public string? ContextSnapshotId { get; set; }
    public long? SpecialtyId { get; set; }
    public string? SpecialtyName { get; set; }
    public long? DoctorId { get; set; }
    public string? DoctorName { get; set; }
    public long? SlotId { get; set; }
    public string? SlotDate { get; set; }
    public string? StartTime { get; set; }
    public string? EndTime { get; set; }
    public string? Reason { get; set; }
    public string? RoomNumber { get; set; }
    public bool IsComplete { get; set; }
    public int Version { get; set; } = 1;
    public string? ConfirmationId { get; set; }
}

public class AiChatRequestDto
{
    [Required]
    [MaxLength(500, ErrorMessage = "Tin nhắn vượt quá 500 ký tự.")]
    public string Message { get; set; } = string.Empty;

    [MaxLength(10, ErrorMessage = "Lịch sử không được vượt quá 10 tin nhắn.")]
    public List<ChatMessageDto> Context { get; set; } = new();

    [MaxLength(64)]
    public string? Intent { get; set; }

    public bool HasOpenBookingWizard { get; set; }
    // The wizard step left open while the patient asked something else, so the answer can point back to it.
    [MaxLength(16), RegularExpression("^[a-z]+$")] public string? OpenBookingWizardStep { get; set; }

    [Range(1, long.MaxValue)]
    public long? PendingSpecialtyId { get; set; }

    [Range(1, long.MaxValue)]
    public long? PendingDoctorId { get; set; }

    [Range(1, long.MaxValue)]
    public long? PendingSlotId { get; set; }

    [RegularExpression(@"^\d{4}-\d{2}-\d{2}$", ErrorMessage = "Ngày khám phải có định dạng yyyy-MM-dd.")]
    public string? PendingSlotDate { get; set; }

    [MaxLength(500)]
    public string? Reason { get; set; }

    [Range(1, int.MaxValue, ErrorMessage = "Phiên bản thảo lịch không hợp lệ.")]
    public int? DraftVersion { get; set; }

    [MaxLength(128)]
    public string? SessionId { get; set; }

    [MaxLength(128)]
    public string? DraftId { get; set; }

    public List<long>? DisplayedDoctorIds { get; set; }
    public List<long>? DisplayedSlotIds { get; set; }
    public string? ContextSnapshotId { get; set; }
}

public class AiChatResponseDto
{
    public List<ClinicManagement.Application.AI.Knowledge.KnowledgeSource> Sources { get; set; } = new();
    public string Message { get; set; } = string.Empty;

    /// <summary>Server-only: an answer was shown but still belongs in the unanswered report (see AiUnansweredReasons).</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string? UnansweredReason { get; set; }

    /// <summary>
    /// Backward-compatibility alias for Message.
    /// </summary>
    public string Reply
    {
        get => Message;
        set => Message = value;
    }

    public string Urgency { get; set; } = "ROUTINE"; // ROUTINE, SOON, EMERGENCY
    public string? SafetyNotice { get; set; }

    public List<AiSpecialtySuggestionDto> SpecialtySuggestions { get; set; } = new();

    /// <summary>
    /// Backward-compatibility alias for SpecialtySuggestions.
    /// </summary>
    public List<AiSpecialtySuggestionDto> SuggestedSpecialties
    {
        get => SpecialtySuggestions;
        set => SpecialtySuggestions = value;
    }

    public List<AiActionDto> Actions { get; set; } = new();
    public List<string> MissingFields { get; set; } = new();
    public AiBookingDraftDto? BookingDraft { get; set; }
    public string PromptVersion { get; set; } = "1.0.0";
    public bool ManualSelectionRequired { get; set; } = false;

    /// <summary>
    /// Operating mode: "Online" (Normal AI operating), "Degraded" (Basic support mode), "Offline".
    /// </summary>
    public string AssistantStatus { get; set; } = "Online";

    /// <summary>
    /// Legacy provider detail retained for compatibility. Use ProviderState for
    /// the stable client contract (NotCalled/Online/Degraded/Unavailable/SafetyBlocked).
    /// </summary>
    public string ProviderStatus { get; set; } = "NotCalled";

    /// <summary>Stable provider state for all copilot clients.</summary>
    public string ProviderState { get; set; } = "NotCalled";

    /// <summary>Stable machine-readable provider failure detail; never a raw exception.</summary>
    public string ProviderFailureCode { get; set; } = AiProviderStatusContract.FailureNone;
    public string ExecutionMode { get; set; } = AiProviderStatusContract.ExecutionDeterministicFallback;
    public bool FallbackActive { get; set; } = true;
    public bool Retryable { get; set; }
    public DateTimeOffset? RetryAfterUtc { get; set; }
    public int? RetryAfterSeconds { get; set; }
    public string? CorrelationId { get; set; }
    public bool ProviderWasCalled { get; set; }
    public int ProviderAttemptCount { get; set; }

    /// <summary>Outcome of the clinic's local LLM for this turn: NotCalled, Success or Failed.</summary>
    public string LocalModelStatus { get; set; } = AiProviderStatusContract.LocalModelNotCalled;

    /// <summary>
    /// Dialogue lifecycle outcome: "Success", "UnclearInput", "ClarificationRequired", "DraftModified", "DraftCancelled", "Confirmed", "NoMatchingDoctor", "NoAvailableSlots", "ProviderUnavailable".
    /// </summary>
    public string? DialogueOutcome { get; set; }

    /// <summary>
    /// Optional clarifying question if the intent was ambiguous or missing required details.
    /// </summary>
    public string? ClarificationPrompt { get; set; }

    /// <summary>
    /// Canonical primary intent identified for the user's turn.
    /// </summary>
    public string? PrimaryIntent { get; set; }

    /// <summary>
    /// Server-issued snapshot ID for the displayed doctor/slot options.
    /// </summary>
    public string? ContextSnapshotId { get; set; }

    /// <summary>
    /// Session identifier bound to the conversation tab/session.
    /// </summary>
    public string? SessionId { get; set; }

    /// <summary>
    /// Server-verified active booking draft lifecycle identifier.
    /// </summary>
    public string? DraftId { get; set; }
    public List<AiToolExecutionResult> ToolResults { get; set; } = new();
}

public class AiChatProviderResult
{
    public string? PlannerSchemaVersion { get; set; }
    public decimal? PlannerConfidence { get; set; }
    public bool IsSuccess { get; set; } = true;
    public string Status { get; set; } = "Success"; // Backward-compatible raw detail.
    public string FailureCode { get; set; } = AiProviderStatusContract.FailureNone;
    public bool Retryable { get; set; }
    public DateTimeOffset? RetryAfterUtc { get; set; }
    public int? RetryAfterSeconds { get; set; }
    public string? CorrelationId { get; set; }
    public bool ProviderWasCalled { get; set; }
    public int ProviderAttemptCount { get; set; }
    public string? ErrorMessage { get; set; }

    /// <summary>Server-set parse diagnostic; never read from generated JSON.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public ClinicManagement.Application.AI.Planning.AiPlannerValidationDiagnostic? Diagnostic { get; set; }

    /// <summary>Server-set, closed-code HTTP rejection diagnostic; never provider text.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public ClinicManagement.Application.AI.Planning.AiProviderHttpDiagnostic? ProviderHttp { get; set; }
    public string Reply { get; set; } = string.Empty;
    public List<string> SuggestedSpecialtyCodes { get; set; } = new();
    public string Urgency { get; set; } = "ROUTINE";
    public string? PrimaryIntent { get; set; }
    public string? SecondaryIntent { get; set; }
    public bool IsClear { get; set; } = true;
    public string? ClarificationPrompt { get; set; }
    public string? ExtractedSpecialtyCode { get; set; }
    public string? ExtractedDoctorName { get; set; } // Verbatim as uttered by the user
    public string? ExtractedDate { get; set; }
    public string? ExtractedTimePreference { get; set; }
    public bool WantsEarliest { get; set; }
    public string? RequestedActionType { get; set; }
    public string? ExtractedReason { get; set; }
    public bool IsCorrection { get; set; }
    public string? NegatedDoctorName { get; set; }
    public string? NegatedSymptom { get; set; }
    public string? CorrectionTarget { get; set; }
    public string? ResponseMode { get; set; }
    public List<AiPlannerToolCall> ToolCalls { get; set; } = new();
    public string? Clarification { get; set; }
    public string? Safety { get; set; }
}

public class SpecialtyClassificationResult
{
    public string SpecialtyCode { get; set; } = string.Empty;
    public float Confidence { get; set; }
    public bool IsClinicallyValidated { get; set; }
    public Dictionary<string, float> AllScores { get; set; } = new();
}
