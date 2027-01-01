using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using ClinicManagement.Application.AI.Conversation;
using ClinicManagement.Application.AI.DTOs;
using ClinicManagement.Application.AI.Interfaces;
using ClinicManagement.Application.AI.Suggestions;
using ClinicManagement.Application.AI.Tools;
using ClinicManagement.Application.Common.Expiry;
using ClinicManagement.Application.Appointments.Interfaces;
using ClinicManagement.Application.Authentication.Interfaces;
using ClinicManagement.Application.Common.Interfaces;
using ClinicManagement.Application.Doctors.DTOs;
using ClinicManagement.Application.Doctors.Interfaces;
using ClinicManagement.Application.Schedules;
using ClinicManagement.Application.Specialties.DTOs;
using ClinicManagement.Application.Specialties.Interfaces;
using ClinicManagement.Infrastructure.AI.ChatBooking;
using ClinicManagement.Infrastructure.AI.SemanticSafety;
using ClinicManagement.Infrastructure.Persistence;
using ClinicManagement.Infrastructure.Appointments;
using ClinicManagement.Infrastructure.Expiry;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ClinicManagement.Infrastructure.AI;

/// <summary>Patient-only local selection flow. No provider, tool executor or appointment writer.</summary>
public sealed partial class AiBookingWizardService(
    ISpecialtyService specialties, IDoctorService doctors, IAppointmentAvailabilityPolicy availability,
    ICurrentUserService currentUser, IDateTimeProvider clock, AppDbContext db,
    IAiSafetyGuard safety, IAiAuditService audit, AiBookingWizardTokens tokens, AiBookingReviewIssuer review,
    IOptions<ExpiryRulesOptions> expiryOptions, PatientSafetyScreen? safetyScreen = null)
{
    private readonly PatientSafetyScreen _safetyScreen = safetyScreen ?? new PatientSafetyScreen(safety, audit, db, currentUser);

    private static readonly string[] Reasons = { "Khám tổng quát", "Tái khám theo hẹn", "Tư vấn kết quả xét nghiệm" };
    private static readonly Regex HintPrefix = new(@"^(?:(?:bac si|bac sy|bs|bsi|doctor|dr|chuyen khoa|khoa|kham)\s+)+", RegexOptions.CultureInvariant);
    private static readonly Regex DoctorScheduleQuestion = new(
        @"\s+(?:(?:kham|lam viec|truc)\s+(?:(?:vao\s+)?(?:ngay|hom)\s+nao|khi nao)|(?:co|con)\s+lich(?:\s+kham)?\s+khong|lich kham(?:\s+the nao)?|khi nao(?:\s+kham)?)(?:\s+(?:a|nhe|nha|vay))?$",
        RegexOptions.CultureInvariant);

    internal static string StripScheduleQuestion(string value)
    {
        var normalized = AiTextNormalizer.Normalize(value);
        var match = DoctorScheduleQuestion.Match(AiTextNormalizer.NormalizeForComparison(normalized).TrimEnd('?', '.', '!', ' '));
        return match.Success ? normalized[..match.Index] : value;
    }

    private static readonly Regex DoctorHintSuffix = new(@"\s+(?:a|nha|nhe|oi|voi|giup|minh|toi)$", RegexOptions.CultureInvariant);
    private const int MaxListedOptions = 12;

    public async Task<AiBookingWizardResponseDto> StepAsync(AiBookingWizardRequestDto request, CancellationToken ct = default)
    {
        var user = currentUser.UserId;
        var typedInput = request.Step switch
        {
            "start" => request.TypedMessage,
            "text" => request.TypedMessage ?? request.Text,
            "reason" => request.Reason,
            _ => null
        };
        var screening = user.HasValue && typedInput is not null ? await _safetyScreen.ScreenTypedAsync(typedInput, request.SessionId, ct, "booking-wizard") : null;
        var guard = screening?.Safety;
        var patientSafety = screening?.Reply;
        // A hint is usually cut from the typed sentence, but a client may send one on its own.
        if (user.HasValue && patientSafety is null && request.Step == "start" && !string.IsNullOrWhiteSpace(request.Hint) &&
            (typedInput is null || !typedInput.Contains(request.Hint, StringComparison.OrdinalIgnoreCase)))
            patientSafety = (await _safetyScreen.ScreenTypedAsync(request.Hint, request.SessionId, ct, "booking-wizard")).Reply;
        AiBookingWizardResponseDto response;
        if (!user.HasValue) response = Error("AUTHENTICATION_REQUIRED", "Bạn cần đăng nhập để đặt lịch.");
        else if (patientSafety is not null) response = SafetyResponse(patientSafety);
        else if (request.Step == "start")
            response = await OnlineBookingBlockedAsync(user.Value, ct)
                ?? await StartAsync(request.Hint, request.TypedMessage, user.Value, request.SessionId, ct, request.SpecialtyId, request.DoctorId);
        else
        {
            var selection = tokens.Read(request.OptionToken, user.Value, request.SessionId, request.Step);
            if (selection is null)
                response = Error("WIZARD_TOKEN_INVALID_OR_EXPIRED", "Lựa chọn không hợp lệ hoặc đã hết hạn. Vui lòng bắt đầu lại.");
            // Runs after the emergency check and goes through the same online-booking lock as "start".
            else if (request.Step == "text" && !AiBookingWizardText.IsQuestion(typedInput) &&
                AiBookingWizardRestart.IsNewRequest(typedInput, clock.VietnamToday, selection.Stage))
                response = await OnlineBookingBlockedAsync(user.Value, ct)
                    ?? await StartAsync(AiBookingWizardRestart.Hint(typedInput), typedInput, user.Value, request.SessionId, ct);
            else if (request.Step == "text")
                response = await TextAsync(selection, typedInput, user.Value, request.SessionId, ct);
            else if (request.Step == "reason" || selection.Preset > 0)
                response = await ReasonAsync(selection, request.Step == "reason" ? typedInput : Reasons[selection.Preset - 1],
                    guard?.IsPromptInjection == true, user.Value, request.SessionId, ct);
            else response = await RenderAsync(selection, user.Value, request.SessionId, ct);
        }

        if (request.Step == "text")
        {
            // The shared audit writer strips unknown fields. Keep this wizard-only schema
            // local: its only input-derived metadata is a number, never text or tokens.
            db.AiAuditLogs.Add(new ClinicManagement.Domain.Entities.AiAuditLog
            {
                UserId = user, SessionId = request.SessionId, ActionType = "BookingWizardStep",
                Outcome = response.AssistantMode, ErrorCode = response.ErrorCode, TimestampUtc = clock.UtcNow,
                MetadataJson = JsonSerializer.Serialize(new
                {
                    source = "booking-wizard", operation = "text", status = response.Step,
                    textLength = typedInput?.Length ?? 0, providerWasCalled = false
                })
            });
            await db.SaveChangesAsync(ct);
        }
        else await audit.LogActionAsync(new AiAuditLogEntry
        {
            UserId = user, SessionId = request.SessionId, ActionType = "BookingWizardStep",
            Outcome = response.AssistantMode, ErrorCode = response.ErrorCode,
            MetadataJson = JsonSerializer.Serialize(new
            {
                source = "booking-wizard", operation = request.Step, status = response.Step,
                reasonLength = request.Step == "reason" ? request.Reason?.Length ?? 0 : 0,
                providerWasCalled = false
            })
        }, ct);
        return response;
    }

    // A hint only chooses where a normal wizard begins. Any miss, ambiguity or
    // failure starts on the specialty step exactly as before, without an error.
    private async Task<AiBookingWizardResponseDto> StartAsync(string? hint, string? typed, Guid user, string session,
        CancellationToken ct, long? specialtyId = null, long? doctorId = null)
    {
        var (preferredDay, dayPart) = AiBookingWizardPreference.Parse(typed, clock.VietnamToday);
        var typedDate = PatientBookingDateParser.Parse(typed, clock.VietnamNow);
        if (preferredDay == 0 && typedDate.Status == BookingDateStatus.Valid) preferredDay = typedDate.Date!.Value.DayNumber;
        if (dayPart == BookingDayPart.None) dayPart = typedDate.Part;
        var fresh = new BookingWizardSelection(Guid.NewGuid(), PreferredDay: preferredDay, DayPart: dayPart);
        var started = await StartFromHintAsync(hint, user, session, ct, specialtyId, doctorId, fresh);
        if (started.Step == "specialty" && started.ErrorCode is null && await SpecialtyInTextAsync(typed, fresh) is { } named)
            started = await RenderAsync(named, user, session, ct);
        if (typedDate.Status == BookingDateStatus.Valid && typedDate.Date is { } askedDate)
        {
            var closedDay = await db.ClinicClosedDays.AsNoTracking()
                .FirstOrDefaultAsync(c => c.ClosedDate == askedDate, ct);
            if (closedDay != null)
                started.Message = $"{ClinicClosedDayMessages.BookingBlocked(closedDay.ClosedDate, closedDay.Reason)} {started.Message}";
        }
        if (TypedDateNotice(typedDate) is { } notice) started.Message = $"{notice} {started.Message}";
        await AppendNearestOpenDayAsync(started, typedDate, user, ct);
        return started;
    }

    private string? TypedDateNotice(BookingDateRequest typed)
    {
        var today = clock.VietnamToday;
        return typed.Status switch
        {
            BookingDateStatus.Invalid => $"Ngày {typed.InvalidText} không tồn tại trên lịch nên chưa được chọn.",
            BookingDateStatus.Past when typed.PastTime => "Khung giờ bạn nhập hôm nay đã qua nên chưa được chọn.",
            BookingDateStatus.Past => $"Ngày {typed.Date!.Value.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)} đã qua nên không thể đặt lịch.",
            BookingDateStatus.TooFar => $"Trợ lý chỉ nhận lịch trong {PatientBookingDateParser.WindowDays} ngày tới (đến {today.AddDays(PatientBookingDateParser.WindowDays - 1).ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}).",
            _ => null
        };
    }

    private async Task<AiBookingWizardResponseDto> StartFromHintAsync(string? hint, Guid user, string session, CancellationToken ct,
        long? specialtyId, long? doctorId, BookingWizardSelection fresh)
    {
        if (specialtyId.HasValue && doctorId.HasValue)
            return await RenderAsync(fresh with { Stage = BookingWizardStage.Day, SpecialtyId = specialtyId.Value, DoctorId = doctorId.Value },
                user, session, ct, keepDoctorStepWhenEmpty: false);
        if (!string.IsNullOrWhiteSpace(hint))
        {
            try
            {
                var choices = new List<DoctorBasicDto>();
                var prefilled = await ResolveHintAsync(hint, fresh, ambiguousDoctors: choices);
                if (choices.Count > 1)
                {
                    var response = new AiBookingWizardResponseDto
                    {
                        Step = "doctor", Message = "Tìm thấy nhiều bác sĩ trùng tên. Bạn hãy chọn bác sĩ muốn khám."
                    };
                    foreach (var doctor in choices)
                        Add(response, fresh with { Stage = BookingWizardStage.Day, SpecialtyId = doctor.SpecialtyId!.Value, DoctorId = doctor.Id },
                            doctor.FullName, user, session);
                    Back(response, fresh, user, session);
                    return response;
                }
                if (prefilled is not null)
                {
                    // A typed doctor name only decides where the wizard opens; an empty day list there is handled on the next pick.
                    var response = await RenderAsync(prefilled, user, session, ct, keepDoctorStepWhenEmpty: false);
                    if (response.ErrorCode is null) return response;
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                // Fall through to the unchanged specialty start.
            }
        }
        return await RenderAsync(fresh, user, session, ct);
    }

    private async Task<BookingWizardSelection?> ResolveHintAsync(string hint, BookingWizardSelection fresh, bool doctorOnly = false, List<DoctorBasicDto>? ambiguousDoctors = null)
    {
        var text = NormalizeHint(hint);
        var scheduleQuestion = DoctorScheduleQuestion.Match(text);
        var name = HintPrefix.Replace(scheduleQuestion.Success ? text[..scheduleQuestion.Index] : text, string.Empty).Trim();
        if (name.Length == 0) return null;

        // Same sources and visible lists as the specialty and doctor steps.
        var aiSpecialties = (await specialties.GetSpecialtiesAsync()).Where(x => x.AiEnabled).OrderBy(x => x.Id).Take(MaxListedOptions).ToList();
        var specialtyIds = aiSpecialties.Select(x => x.Id).ToHashSet();
        var listedDoctors = (await GetWizardDoctorsAsync())
            .Where(x => x.SpecialtyId.HasValue && specialtyIds.Contains(x.SpecialtyId.Value))
            .GroupBy(x => x.SpecialtyId!.Value)
            .SelectMany(group => group.OrderBy(x => x.Id).Take(MaxListedOptions))
            .DistinctBy(x => x.Id)
            .ToList();
        List<DoctorBasicDto> MatchDoctors(string candidate) => listedDoctors.Where(doctor =>
        {
            var fullName = NormalizeHint(doctor.FullName);
            return fullName.Length > 0 && (candidate == fullName || candidate == fullName.Split(' ')[^1]);
        }).ToList();
        var candidate = name;
        var doctorMatches = MatchDoctors(candidate);
        while (doctorMatches.Count == 0 && DoctorHintSuffix.Match(candidate) is { Success: true } suffix)
        {
            candidate = candidate[..suffix.Index];
            doctorMatches = MatchDoctors(candidate);
        }
        if (doctorMatches.Count == 1)
            return fresh with { Stage = BookingWizardStage.Day, SpecialtyId = doctorMatches[0].SpecialtyId!.Value, DoctorId = doctorMatches[0].Id, AnyDoctor = false };
        if (scheduleQuestion.Success && doctorMatches.Count > 1) ambiguousDoctors?.AddRange(doctorMatches);
        if (doctorOnly || doctorMatches.Count > 1) return null;

        var specialtyMatches = aiSpecialties.Where(specialty =>
        {
            var specialtyName = NormalizeHint(specialty.SpecialtyName);
            var core = string.Join(' ', specialtyName.Split(' ').Where(word => word != "khoa"));
            return specialtyName.Length > 0 && (name == specialtyName || (core.Length > 0 && name == core) ||
                specialty.SpecialtyCode == "SP06" && Regex.IsMatch(text, @"\b(?:kham tim|khoa tim|bac si tim|benh tim)\b"));
        }).ToList();
        return specialtyMatches.Count == 1
            ? fresh with { Stage = BookingWizardStage.Doctor, SpecialtyId = specialtyMatches[0].Id }
            : null;
    }

    private static string NormalizeHint(string? value) =>
        Regex.Replace(Regex.Replace(AiTextNormalizer.NormalizeForComparison(value), @"[^a-z0-9\s]", " "), @"\s+", " ").Trim();

    private async Task<AiBookingWizardResponseDto> RenderAsync(BookingWizardSelection state, Guid user, string session, CancellationToken ct,
        bool keepDoctorStepWhenEmpty = true)
    {
        List<EligibleAppointmentFacility>? facilities = null;
        if (state.Stage >= BookingWizardStage.Facility)
        {
            if (!(await EvaluateAsync(state, user, ct)).IsAvailable) return await RefreshSlotsAsync(state, user, session, ct);
            facilities = await AppointmentFacilityResolver.GetEligibleAsync(db, state.DoctorId, state.SpecialtyId, ct);
            if (facilities.Count == 0) return Error("FACILITY_NOT_AVAILABLE", "Bác sĩ không có cơ sở phù hợp còn hoạt động cho chuyên khoa này. Vui lòng chọn bác sĩ khác.");
            if (state.FacilityId.HasValue && !facilities.Any(facility => facility.Id == state.FacilityId.Value))
                return Error("FACILITY_SCOPE_DENIED", "Cơ sở đã chọn không còn phù hợp. Vui lòng bắt đầu lại đặt lịch.");
            if (state.Stage == BookingWizardStage.Facility && facilities.Count == 1)
                state = state with { Stage = BookingWizardStage.Reason, FacilityId = facilities[0].Id };
        }
        var response = new AiBookingWizardResponseDto
        {
            Step = state.Stage.ToString().ToLowerInvariant(),
            Suggestions = AiSuggestionCatalog.ForRole(AiActorRole.Patient, false)
        };
        var specialtyList = await specialties.GetSpecialtiesAsync();
        var specialty = specialtyList.FirstOrDefault(x => x.Id == state.SpecialtyId && x.AiEnabled);
        if (state.Stage != BookingWizardStage.Specialty && specialty is null)
            return Error("SPECIALTY_NOT_AVAILABLE", "Chuyên khoa không còn nhận đặt lịch qua trợ lý. Vui lòng bắt đầu lại.");
        var doctorList = state.Stage >= BookingWizardStage.Day ? await GetWizardDoctorsAsync(state.SpecialtyId, ct) : null;
        var doctor = doctorList?.FirstOrDefault(x => x.Id == state.DoctorId && x.SpecialtyId == state.SpecialtyId);
        if (state.Stage >= BookingWizardStage.Day && state.DoctorId > 0 && doctor is null)
            return Error("DOCTOR_NOT_AVAILABLE", "Bác sĩ không còn khả dụng. Vui lòng bắt đầu lại.");
        response.Summary = state.Stage == BookingWizardStage.Specialty ? null : new AiBookingWizardSummaryDto
        {
            SpecialtyName = specialty?.SpecialtyName, DoctorName = doctor?.FullName,
            FacilityName = facilities?.FirstOrDefault(facility => facility.Id == state.FacilityId)?.Name,
            RequiresFacilitySelection = facilities?.Count > 1,
            SlotDate = state.Day > 0 ? DateOnly.FromDayNumber(state.Day).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : null
        };
        switch (state.Stage)
        {
            case BookingWizardStage.Specialty:
                response.Title = "Chọn chuyên khoa";
                response.Message = "Chọn chuyên khoa bạn muốn đặt lịch khám.";
                foreach (var item in specialtyList.Where(x => x.AiEnabled).OrderBy(x => x.Id).Take(12))
                    Add(response, state with { Stage = BookingWizardStage.Doctor, SpecialtyId = item.Id }, item.SpecialtyName, user, session);
                break;
            case BookingWizardStage.Doctor:
                response.Title = "Chọn bác sĩ";
                response.Message = "Chọn bác sĩ hoặc xem lịch trống gần nhất của chuyên khoa.";
                foreach (var item in (await GetWizardDoctorsAsync(state.SpecialtyId, ct)).OrderBy(x => x.Id).Take(12))
                    Add(response, state with { Stage = BookingWizardStage.Day, DoctorId = item.Id, AnyDoctor = false }, item.FullName, user, session);
                Add(response, state with { Stage = BookingWizardStage.Day, DoctorId = 0, AnyDoctor = true }, "Bác sĩ nào cũng được (lịch gần nhất)", user, session);
                Back(response, state with { Stage = BookingWizardStage.Specialty, SpecialtyId = 0 }, user, session);
                break;
            case BookingWizardStage.Day:
                response.Title = "Chọn ngày khám";
                var available = await SlotsAsync(state, user, ct);
                if (available.Count == 0 && state.AnyDoctor && (await GetWizardDoctorsAsync(state.SpecialtyId, ct)).Count > 0)
                    return await NoSlotsForSpecialtyAsync(state, user, session, ct);
                if (available.Count == 0 && !state.AnyDoctor && doctor is not null && keepDoctorStepWhenEmpty)
                    return await NoSlotsForDoctorAsync(state, doctor.FullName, user, session, ct);
                var inPart = available.Where(x => AiBookingWizardPreference.Matches(state.DayPart, x.StartTime)).ToList();
                if (inPart.Count == 0) state = state with { DayPart = BookingDayPart.None, PreferredDay = 0 };
                else available = inPart;
                var days = available.Select(x => x.SlotDate).Distinct().OrderBy(x => x).Take(7).ToList();
                var part = AiBookingWizardPreference.Label(state.DayPart);
                response.Message = days.Count == 0 ? "Không có lịch trống trong 14 ngày tới. Bạn có thể quay lại chọn bác sĩ khác."
                    : part.Length > 0 ? $"Các ngày còn lịch trống {part} trong 14 ngày tới." : "Các ngày còn lịch trống trong 14 ngày tới.";
                if (state.PreferredDay > 0 && days.Any(day => day.DayNumber == state.PreferredDay))
                {
                    var preferred = DateOnly.FromDayNumber(state.PreferredDay);
                    response.Message = $"Đã chọn sẵn ngày {preferred.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}{(part.Length > 0 ? $", {part}" : "")} theo yêu cầu của bạn. Bấm ngày để xem khung giờ hoặc chọn ngày khác.";
                    Add(response, state with { Stage = BookingWizardStage.Slot, Day = state.PreferredDay }, preferred.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture), user, session, part.Length > 0 ? part : null);
                    Add(response, state with { PreferredDay = 0 }, OtherDayLabel, user, session);
                }
                else
                {
                    if (state.PreferredDay > 0 && days.Count > 0)
                        response.Message = $"Ngày {DateOnly.FromDayNumber(state.PreferredDay).ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)} không còn lịch trống{(part.Length > 0 ? $" {part}" : "")}. Các ngày còn trống bên dưới.";
                    foreach (var day in days)
                        Add(response, state with { Stage = BookingWizardStage.Slot, Day = day.DayNumber, PreferredDay = 0 }, day.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture), user, session);
                }
                Back(response, state with { Stage = BookingWizardStage.Doctor, DoctorId = 0, Day = 0, SlotId = 0, PreferredDay = 0 }, user, session);
                break;
            case BookingWizardStage.Slot:
                response.Title = "Chọn khung giờ";
                var daySlots = (await SlotsAsync(state, user, ct)).Where(x => x.SlotDate.DayNumber == state.Day).ToList();
                var partSlots = daySlots.Where(x => AiBookingWizardPreference.Matches(state.DayPart, x.StartTime)).ToList();
                var filtered = state.DayPart != BookingDayPart.None && partSlots.Count > 0;
                var slots = (filtered ? partSlots : daySlots).Take(12).ToList();
                response.Message = slots.Count == 0 ? "Ngày này không còn lịch trống. Vui lòng quay lại chọn ngày khác."
                    : filtered ? $"Các khung giờ còn trống {AiBookingWizardPreference.Label(state.DayPart)} ({PartRange(state.DayPart)})." : "Chọn khung giờ còn trống.";
                foreach (var slot in slots)
                {
                    var name = doctorList?.FirstOrDefault(x => x.Id == slot.DoctorId)?.FullName;
                    Add(response, state with { Stage = BookingWizardStage.Facility, DoctorId = slot.DoctorId, SlotId = slot.SlotId, FacilityId = null },
                        $"{slot.StartTime:HH:mm} – {slot.EndTime:HH:mm}", user, session, state.DoctorId == 0 ? name : null);
                }
                if (filtered && daySlots.Count > partSlots.Count)
                    Add(response, state with { DayPart = BookingDayPart.None }, AllSlotsLabel, user, session);
                Back(response, state with { Stage = BookingWizardStage.Day, Day = 0, SlotId = 0, PreferredDay = 0 }, user, session);
                break;
            case BookingWizardStage.Facility:
                response.Title = "Chọn cơ sở";
                response.Message = "Bác sĩ có lịch khám tại nhiều cơ sở phù hợp. Vui lòng chọn cơ sở bạn muốn đến khám.";
                foreach (var facility in facilities!)
                    Add(response, state with { Stage = BookingWizardStage.Reason, FacilityId = facility.Id }, facility.Name, user, session);
                Back(response, state with { Stage = BookingWizardStage.Slot, DoctorId = state.AnyDoctor ? 0 : state.DoctorId, SlotId = 0, FacilityId = null }, user, session);
                break;
            case BookingWizardStage.Reason:
                response.Title = "Lý do khám";
                response.Message = "Chọn lý do có sẵn hoặc nhập lý do từ 10 đến 500 ký tự; không gửi thông tin định danh.";
                response.ReasonToken = tokens.Issue(user, session, state with { Preset = 0 }, BookingWizardOperation.Reason);
                for (byte i = 0; i < Reasons.Length; i++)
                    response.Options.Add(new(tokens.Issue(user, session, state with { Preset = (byte)(i + 1) }, BookingWizardOperation.Preset), Reasons[i]));
                var check = await EvaluateAsync(state, user, ct);
                if (!check.IsAvailable) return await RefreshSlotsAsync(state, user, session, ct);
                response.Summary!.StartTime = check.StartTime?.ToString("HH:mm", CultureInfo.InvariantCulture);
                response.Summary.EndTime = check.EndTime?.ToString("HH:mm", CultureInfo.InvariantCulture);
                Back(response, facilities?.Count > 1
                    ? state with { Stage = BookingWizardStage.Facility, FacilityId = null, Preset = 0 }
                    : state with { Stage = BookingWizardStage.Slot, DoctorId = state.AnyDoctor ? 0 : state.DoctorId, SlotId = 0, FacilityId = null, Preset = 0 }, user, session);
                break;
            default: return Error("WIZARD_TOKEN_INVALID_OR_EXPIRED", "Lựa chọn không hợp lệ. Vui lòng bắt đầu lại.");
        }
        if (state.Stage <= BookingWizardStage.Facility)
            response.TextToken = tokens.Issue(user, session, state with { Preset = 0 }, BookingWizardOperation.Text);
        return response;
    }

    private async Task<AiBookingWizardResponseDto> TextAsync(BookingWizardSelection state, string? input, Guid user, string session, CancellationToken ct)
    {
        // A typed day replaces the start preference, so every available day must be matchable.
        if (state.Stage == BookingWizardStage.Day) state = state with { PreferredDay = 0 };
        // Resolve only against the currently rendered options, including their limits and availability checks.
        var response = await RenderAsync(state, user, session, ct);
        if (response.Step != state.Stage.ToString().ToLowerInvariant() || response.TextToken is null ||
            AiBookingWizardText.IsQuestion(input) && !PatientChatBookingIntent.WantsAnyDoctor(input) && !PatientChatBookingIntent.WantsAnySpecialty(input))
        {
            response.RouteToChat = true;
            return response;
        }
        var text = AiTextNormalizer.NormalizeForComparison(input);
        var message = $"Mình chưa xác định được lựa chọn \"{AiTextNormalizer.Normalize(input)}\". Bạn chọn giúp một mục bên dưới nhé.";
        AiBookingWizardOptionDto? option = null;
        if (!string.IsNullOrWhiteSpace(input) && input.Length <= 200 && await AnswerStepPreferenceAsync(state, input, response, user, session, ct) is { } answered)
            return answered;
        if (string.IsNullOrWhiteSpace(input) || input.Length > 200)
            message = "Vui lòng nhập lựa chọn từ 1 đến 200 ký tự hoặc chọn một mục bên dưới nhé.";
        else if (state.Stage == BookingWizardStage.Day && ParseDay(text, clock.VietnamToday) is { } day)
        {
            var label = day.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
            var remaining = string.Join(", ", response.Options.Select(item => item.Label));
            if (remaining.Length == 0) remaining = "không có";
            if (day < clock.VietnamToday)
                message = response.Options.FirstOrDefault(item => ParseDay(item.Label, clock.VietnamToday) is not null) is { } nearest
                    ? $"Ngày {label} đã qua nên không thể đặt lịch. Ngày gần nhất còn lịch trống là {nearest.Label}. Các ngày còn trống: {remaining}."
                    : $"Ngày {label} đã qua. Các ngày còn trống: {remaining}.";
            else if (await db.ClinicClosedDays.AsNoTracking().FirstOrDefaultAsync(c => c.ClosedDate == day, ct) is { } closedDay)
                message = $"{ClinicClosedDayMessages.BookingBlocked(closedDay.ClosedDate, closedDay.Reason)} Các ngày còn trống: {remaining}.";
            else if (day > clock.VietnamToday.AddDays(13))
                message = "Trợ lý chỉ xem được lịch trong 14 ngày tới. Bạn chọn một ngày bên dưới hoặc đặt lịch trên trang Đặt lịch khám nhé.";
            else
            {
                option = response.Options.SingleOrDefault(item => item.Label == label);
                message = $"Ngày {label}{(response.Summary?.DoctorName is { Length: > 0 } name ? $" bác sĩ {name}" : "")} không còn lịch trống. Các ngày còn trống: {remaining}.";
            }
        }
        else if (state.Stage == BookingWizardStage.Slot && ParseTime(text) is { } time)
        {
            var label = time.ToString("HH:mm", CultureInfo.InvariantCulture);
            var matches = response.Options.Where(item => item.Label.StartsWith(label + " ", StringComparison.Ordinal)).ToList();
            if (matches.Count == 1) option = matches[0];
            message = matches.Count > 1
                ? $"Có nhiều khung giờ {label}. Bạn chọn giúp một mục bên dưới nhé."
                : $"Không có khung giờ {label}. Các khung còn trống: {string.Join(", ", response.Options.Select(item => item.Label))}.";
        }
        else if (state.Stage is BookingWizardStage.Specialty or BookingWizardStage.Doctor or BookingWizardStage.Facility)
        {
            var matches = response.Options.Where(item =>
            {
                var label = NormalizeHint(item.Label);
                var candidate = NormalizeHint(input);
                if (state.Stage is BookingWizardStage.Specialty or BookingWizardStage.Doctor)
                {
                    label = HintPrefix.Replace(label, string.Empty);
                    candidate = HintPrefix.Replace(candidate, string.Empty);
                }
                if (state.Stage == BookingWizardStage.Specialty)
                    label = string.Join(' ', label.Split(' ').Where(word => word != "khoa"));
                return label.Length > 0 && (candidate == label || candidate == NormalizeHint(item.Label));
            }).ToList();
            if (matches.Count == 1) option = matches[0];
            else if (matches.Count == 0 && state.Stage == BookingWizardStage.Specialty &&
                await ResolveHintAsync(input, state, doctorOnly: true) is { } doctorSelection)
                return await RenderAsync(doctorSelection, user, session, ct);
        }
        if (option is not null && tokens.Read(option.Token, user, session, "pick") is { } selection)
            return await RenderAsync(selection, user, session, ct);
        response.Message = message;
        response.AssistantMode = "Clarifying";
        response.RouteToChat = true;
        return response;
    }

    // Short answers that are not an option label: a part of day, "any doctor/specialty" or "earliest".
    private async Task<AiBookingWizardResponseDto?> AnswerStepPreferenceAsync(BookingWizardSelection state, string input,
        AiBookingWizardResponseDto rendered, Guid user, string session, CancellationToken ct)
    {
        var typed = PatientBookingDateParser.Parse(input, clock.VietnamNow);
        AiBookingWizardOptionDto? Option(Func<string, bool> match) => rendered.Options.FirstOrDefault(item => match(AiTextNormalizer.NormalizeForComparison(item.Label)));
        AiBookingWizardOptionDto? pick = state.Stage switch
        {
            BookingWizardStage.Doctor when PatientChatBookingIntent.WantsAnyDoctor(input) || typed.Earliest && typed.Status == BookingDateStatus.None =>
                Option(label => label.StartsWith("bac si nao cung duoc", StringComparison.Ordinal)),
            BookingWizardStage.Specialty when NamesGeneralCheckup(input) =>
                Option(label => label.Contains("noi tong quat", StringComparison.Ordinal)),
            BookingWizardStage.Day when typed.Earliest && typed.Status == BookingDateStatus.None => rendered.Options.FirstOrDefault(),
            _ => null
        };
        if (pick is not null && tokens.Read(pick.Token, user, session, "pick") is { } picked)
            return await RenderAsync(picked, user, session, ct);
        // "Any doctor" before a specialty is chosen never picks one silently: the specialty list is asked again.
        if (state.Stage == BookingWizardStage.Specialty &&
            (PatientChatBookingIntent.WantsAnyDoctor(input) || PatientChatBookingIntent.WantsAnySpecialty(input)))
        {
            rendered.Message = "Bạn chưa chọn chuyên khoa nên trợ lý chưa chọn bác sĩ. Bạn chọn chuyên khoa bên dưới (chưa rõ thì chọn Nội tổng quát), " +
                "sau đó có thể chọn \"Bác sĩ nào cũng được\".";
            rendered.AssistantMode = "Clarifying";
            return rendered;
        }
        var onlyPart = typed.Part != BookingDayPart.None && typed.Status == BookingDateStatus.None && typed.Time is null &&
            state.Stage is BookingWizardStage.Specialty or BookingWizardStage.Doctor or BookingWizardStage.Day;
        if (!onlyPart) return null;
        var withPart = await RenderAsync(state with { DayPart = typed.Part }, user, session, ct);
        if (withPart.ErrorCode is null && state.Stage != BookingWizardStage.Day)
            withPart.Message = $"Đã ghi nhận bạn muốn khám {AiBookingWizardPreference.Label(typed.Part)}. {withPart.Message}";
        return withPart;
    }

    private static bool NamesGeneralCheckup(string input) =>
        Regex.IsMatch(AiTextNormalizer.NormalizeForComparison(input), @"\b(?:kham tong quat|noi tong quat|tong quat)\b") &&
        !PatientChatBookingIntent.WantsAnyDoctor(input);

    // A specialty named anywhere in the typed sentence ("đặt lịch khám da liễu thứ 6 tuần sau"). A one-word name
    // ("nhi", "mắt") counts only after "khám"/"khoa", since unaccented it is also an everyday word.
    private async Task<BookingWizardSelection?> SpecialtyInTextAsync(string? typed, BookingWizardSelection fresh)
    {
        if (string.IsNullOrWhiteSpace(typed)) return null;
        var text = $" {NormalizeHint(typed)} ";
        var matches = (await specialties.GetSpecialtiesAsync()).Where(x => x.AiEnabled).OrderBy(x => x.Id).Take(MaxListedOptions)
            .Where(specialty =>
            {
                var name = NormalizeHint(specialty.SpecialtyName);
                var core = string.Join(' ', name.Split(' ').Where(word => word != "khoa"));
                if (core.Length == 0) return false;
                return core.Contains(' ')
                    ? text.Contains($" {name} ", StringComparison.Ordinal) || text.Contains($" {core} ", StringComparison.Ordinal)
                    : Regex.IsMatch(text, $@"\b(?:kham|khoa|chuyen khoa) (?:{Regex.Escape(core)}|{Regex.Escape(name)})\b");
            }).ToList();
        return matches.Count == 1 ? fresh with { Stage = BookingWizardStage.Doctor, SpecialtyId = matches[0].Id } : null;
    }

    internal static DateOnly? ParseDay(string text, DateOnly today, bool includeTodayForWeekday = false)
    {
        var numeric = Regex.Match(text, @"(?<![\d/\-])(\d{1,2})([/\-])(\d{1,2})(?:\2(\d{4}))?(?![\d/\-])");
        if (numeric.Success)
        {
            var day = int.Parse(numeric.Groups[1].Value, CultureInfo.InvariantCulture);
            var month = int.Parse(numeric.Groups[3].Value, CultureInfo.InvariantCulture);
            var hasYear = numeric.Groups[4].Success;
            // A yearless dash date is deliberately not one of the accepted formats.
            if (!hasYear && numeric.Groups[2].Value != "/") return null;
            var year = hasYear ? int.Parse(numeric.Groups[4].Value, CultureInfo.InvariantCulture) : today.Year;
            var date = CalendarDay(year, month, day);
            if (!hasYear && date < today) date = CalendarDay(year + 1, month, day);
            return date;
        }
        if (Regex.IsMatch(text, @"\bhom nay\b")) return today;
        if (Regex.IsMatch(text, @"\b(ngay kia|mot)\b")) return today.AddDays(2);
        if (Regex.IsMatch(text, @"\bmai\b")) return today.AddDays(1);
        var weekday = Regex.Match(text, @"\b(?:thu\s+([2-7])|chu nhat)\b(?:\s+(tuan sau))?");
        if (weekday.Success)
        {
            var target = weekday.Groups[1].Success ? int.Parse(weekday.Groups[1].Value, CultureInfo.InvariantCulture) - 1 : 0;
            if (weekday.Groups[2].Success)
            {
                var monday = today.AddDays(-(((int)today.DayOfWeek + 6) % 7)).AddDays(7);
                return monday.AddDays((target + 6) % 7);
            }
            var days = (target - (int)today.DayOfWeek + 7) % 7;
            return today.AddDays(days == 0 && !includeTodayForWeekday ? 7 : days);
        }
        var dayOnly = Regex.Match(text, @"\bngay\s+(\d{1,2})\b(?![/\d-])");
        if (!dayOnly.Success) return null;
        var requested = int.Parse(dayOnly.Groups[1].Value, CultureInfo.InvariantCulture);
        if (requested < today.Day)
        {
            var nextMonth = new DateOnly(today.Year, today.Month, 1).AddMonths(1);
            return CalendarDay(nextMonth.Year, nextMonth.Month, requested);
        }
        return CalendarDay(today.Year, today.Month, requested);
    }

    private static DateOnly? CalendarDay(int year, int month, int day) =>
        year is >= 1 and <= 9999 && month is >= 1 and <= 12 && day >= 1 && day <= DateTime.DaysInMonth(year, month)
            ? new DateOnly(year, month, day) : null;

    private static TimeOnly? ParseTime(string text)
    {
        var match = Regex.Match(text, @"(?<![\d:])(\d{1,2})\s*(?:(?:h|gio)\s*(?:(\d{1,2})|(?<half>ruoi))?|:\s*(\d{2}))(?!\d)");
        if (!match.Success) return null;
        var hour = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
        var minute = match.Groups["half"].Success ? 30 : match.Groups[2].Success
            ? int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture) : match.Groups[3].Success
                ? int.Parse(match.Groups[3].Value, CultureInfo.InvariantCulture) : 0;
        if (hour > 23 || minute > 59) return null;
        var afternoon = Regex.IsMatch(text, @"\bchieu\b");
        var morning = Regex.IsMatch(text, @"\bsang\b");
        if ((morning && afternoon) || ((morning || afternoon) && hour is < 1 or > 12)) return null;
        if (afternoon && hour < 12) hour += 12;
        if (morning && hour == 12) hour = 0;
        return new TimeOnly(hour, minute);
    }

    // Carries the /ai/chat safety reply as is, so the client closes the wizard and shows it exactly like chat does.
    private static AiBookingWizardResponseDto SafetyResponse(AiChatResponseDto reply)
    {
        var emergency = Error(reply.Urgency == "EMERGENCY" ? "EMERGENCY" : "SELF_HARM_RISK", reply.Message);
        emergency.Step = "stopped";
        emergency.AssistantMode = "SafetyBlocked";
        emergency.Actions.AddRange(reply.Actions);
        emergency.PatientSafety = reply;
        return emergency;
    }

    private async Task<AiBookingWizardResponseDto> ReasonAsync(BookingWizardSelection state, string? reason, bool isPromptInjection, Guid user, string session, CancellationToken ct)
    {
        reason = reason?.Trim() ?? "";
        if (isPromptInjection)
            return await ReasonErrorAsync("PROMPT_INJECTION", "Yêu cầu vượt phạm vi đã bị chặn. Vui lòng nhập nhu cầu khám.", state, user, session, ct);
        if (AiMedicalScopeGuard.IsPrescriptionRequest(reason))
            return await ReasonErrorAsync("MEDICAL_PRESCRIPTION_OUT_OF_SCOPE", "Tôi không thể kê đơn hoặc hướng dẫn liều dùng qua cuộc trò chuyện. Vui lòng nhập nhu cầu khám.", state, user, session, ct);
        if (AiPatientInputScreening.ContainsPii(reason))
            return await ReasonErrorAsync("PII_BLOCKED", "Vui lòng bỏ SĐT, Email hoặc CCCD khỏi lý do khám.", state, user, session, ct);
        if (AiPatientInputScreening.IsPromptInjection(reason))
            return await ReasonErrorAsync("PROMPT_INJECTION", "Yêu cầu vượt phạm vi đã bị chặn. Vui lòng nhập nhu cầu khám.", state, user, session, ct);
        if (!AiActionValidator.IsValidBookingReason(reason))
            return await ReasonErrorAsync("INVALID_REASON", "Lý do khám phải hợp lệ và dài từ 10 đến 500 ký tự.", state, user, session, ct);
        var slot = await EvaluateAsync(state, user, ct);
        if (!slot.IsAvailable) return await RefreshSlotsAsync(state, user, session, ct);
        var facilities = await AppointmentFacilityResolver.GetEligibleAsync(db, state.DoctorId, state.SpecialtyId, ct);
        if (facilities.Count == 0) return Error("FACILITY_NOT_AVAILABLE", "Bác sĩ không có cơ sở phù hợp còn hoạt động cho chuyên khoa này. Vui lòng chọn bác sĩ khác.");
        if (!state.FacilityId.HasValue)
        {
            if (facilities.Count > 1) return await RenderAsync(state with { Stage = BookingWizardStage.Facility }, user, session, ct);
            state = state with { FacilityId = facilities[0].Id };
        }
        var facility = facilities.FirstOrDefault(item => item.Id == state.FacilityId);
        if (facility is null) return Error("FACILITY_SCOPE_DENIED", "Cơ sở đã chọn không còn phù hợp. Vui lòng bắt đầu lại đặt lịch.");
        var draft = new AiBookingDraftDto
        {
            DraftId = $"draft_{state.DraftId:N}", SessionId = session, Version = 1,
            SpecialtyId = state.SpecialtyId, SpecialtyName = slot.SpecialtyName,
            DoctorId = state.DoctorId, DoctorName = slot.DoctorName, SlotId = state.SlotId,
            FacilityId = facility.Id, FacilityName = facility.Name,
            SlotDate = slot.SlotDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            StartTime = slot.StartTime?.ToString("HH:mm", CultureInfo.InvariantCulture),
            EndTime = slot.EndTime?.ToString("HH:mm", CultureInfo.InvariantCulture), Reason = reason, IsComplete = true
        };
        var chat = new AiChatResponseDto { BookingDraft = draft };
        if (!await review.IssueAsync(new AiChatRequestDto(), chat, draft, session, draft.DraftId, 1, null, ct, slot))
            return await ReasonErrorAsync("WIZARD_REVIEW_REJECTED", chat.Message ?? "Không thể xác nhận lựa chọn. Vui lòng bắt đầu lại.", state, user, session, ct);
        var response = new AiBookingWizardResponseDto
        {
            Step = "review", Title = "Xem lại thông tin khám", Message = chat.Message!,
            ReviewAction = chat.Actions.Single(x => x.Type == AiActionTypes.ReviewBooking),
            ConfirmAction = chat.Actions.Single(x => x.Type == AiActionTypes.ConfirmBooking),
            Summary = new() { SpecialtyName = draft.SpecialtyName, DoctorName = draft.DoctorName,
                FacilityName = facility.Name, RequiresFacilitySelection = facilities.Count > 1,
                SlotDate = draft.SlotDate, StartTime = draft.StartTime, EndTime = draft.EndTime, ReasonProvided = true }
        };
        Back(response, state with { Preset = 0 }, user, session);
        return response;
    }

    private async Task<AiBookingWizardResponseDto> ReasonErrorAsync(string code, string message, BookingWizardSelection state, Guid user, string session, CancellationToken ct)
    {
        var response = await RenderAsync(state with { Preset = 0 }, user, session, ct);
        response.ErrorCode = code; response.Message = message; response.AssistantMode = "Clarifying";
        return response;
    }

    private async Task<AiBookingWizardResponseDto> RefreshSlotsAsync(BookingWizardSelection state, Guid user, string session, CancellationToken ct)
    {
        var response = await RenderAsync(state with { Stage = BookingWizardStage.Slot, DoctorId = state.AnyDoctor ? 0 : state.DoctorId, SlotId = 0, FacilityId = null, Preset = 0 }, user, session, ct);
        response.Message = "Khung giờ này vừa không còn khả dụng. Vui lòng chọn giờ mới hoặc quay lại chọn ngày khác.";
        response.ErrorCode = "SLOT_UNAVAILABLE";
        return response;
    }

    private const string OtherDayLabel = "Chọn ngày khác";
    private const string AllSlotsLabel = "Xem mọi khung giờ trong ngày";
    private const string ReceptionContactRoute = "/locations";

    private static string PartRange(BookingDayPart part)
    {
        var (from, to) = part switch
        {
            BookingDayPart.Morning => (AiBookingWizardPreference.MorningStart, AiBookingWizardPreference.AfternoonStart),
            BookingDayPart.Afternoon => (AiBookingWizardPreference.AfternoonStart, AiBookingWizardPreference.EveningStart),
            _ => (AiBookingWizardPreference.EveningStart, AiBookingWizardPreference.EveningEnd)
        };
        return $"{from.ToString("HH:mm", CultureInfo.InvariantCulture)}–{to.ToString("HH:mm", CultureInfo.InvariantCulture)}";
    }

    private async Task<AiBookingWizardResponseDto?> OnlineBookingBlockedAsync(Guid user, CancellationToken ct)
    {
        if (await PatientAsync(user, ct) is not { } patientId ||
            await NoShowRestrictionRule.GetBlockedUntilAsync(db, clock, expiryOptions.Value, patientId) is not { } until) return null;
        var blocked = Error("ONLINE_BOOKING_BLOCKED", NoShowRestrictionRule.Message(until, expiryOptions.Value));
        blocked.Step = "stopped";
        blocked.Title = "Tạm khóa đặt lịch online";
        blocked.Actions.Add(ContactReception());
        return blocked;
    }

    // Any-doctor already covers every doctor of the specialty, so the doctor step is where another choice can be made.
    private async Task<AiBookingWizardResponseDto> NoSlotsForSpecialtyAsync(BookingWizardSelection state, Guid user, string session, CancellationToken ct)
    {
        var response = await RenderAsync(state with { Stage = BookingWizardStage.Doctor, DoctorId = 0, AnyDoctor = false, Day = 0, SlotId = 0, PreferredDay = 0 }, user, session, ct);
        response.Options.Clear();
        response.ErrorCode = "NO_AVAILABLE_SLOTS";
        response.AssistantMode = "Clarifying";
        response.Message = $"Chuyên khoa {response.Summary?.SpecialtyName} không có lịch trống trong 14 ngày tới. Bạn có thể quay lại chọn chuyên khoa khác hoặc liên hệ lễ tân để được hỗ trợ.";
        response.Actions.Add(ContactReception());
        return response;
    }

    // A chosen doctor without slots keeps the patient on the doctor step with the remaining doctors.
    private async Task<AiBookingWizardResponseDto> NoSlotsForDoctorAsync(BookingWizardSelection state, string doctorName, Guid user, string session, CancellationToken ct)
    {
        var response = await RenderAsync(state with { Stage = BookingWizardStage.Doctor, DoctorId = 0, AnyDoctor = false, Day = 0, SlotId = 0, PreferredDay = 0 }, user, session, ct);
        response.Options.RemoveAll(option => option.Label == doctorName);
        response.ErrorCode = "NO_AVAILABLE_SLOTS";
        response.AssistantMode = "Clarifying";
        response.Message = $"Bác sĩ {doctorName} không có lịch trống trong 14 ngày tới. Bạn có thể chọn bác sĩ khác, quay lại chọn chuyên khoa khác hoặc liên hệ lễ tân để được hỗ trợ.";
        response.Actions.Add(ContactReception());
        return response;
    }

    private static AiActionDto ContactReception() => new()
    {
        Id = "act-contact-reception", Type = AiActionTypes.ContactReception, Label = "Liên hệ lễ tân", Style = "secondary",
        Payload = new() { TargetUrl = ReceptionContactRoute }
    };

    private async Task<long?> PatientAsync(Guid user, CancellationToken ct) =>
        await db.Patients.AsNoTracking().Where(x => x.UserId == user).Select(x => (long?)x.Id).SingleOrDefaultAsync(ct);

    private async Task<SlotAvailabilityResult> EvaluateAsync(BookingWizardSelection state, Guid user, CancellationToken ct) =>
        await availability.EvaluateSlotAvailabilityAsync(new SlotAvailabilityRequest
        {
            SlotId = state.SlotId, DoctorId = state.DoctorId, SpecialtyId = state.SpecialtyId,
            PatientId = await PatientAsync(user, ct), CheckAiEnabledSpecialty = true
        }, ct);

    private async Task<List<AvailableSlotDto>> SlotsAsync(BookingWizardSelection state, Guid user, CancellationToken ct)
    {
        var today = DateOnly.FromDateTime(clock.UtcNow.AddHours(7));
        var active = (await GetWizardDoctorsAsync(state.SpecialtyId, ct)).Select(x => x.Id).ToHashSet();
        var slots = await availability.GetAvailableSlotsAsync(new BatchSlotAvailabilityRequest
        {
            SpecialtyId = state.SpecialtyId, DoctorId = state.DoctorId > 0 ? state.DoctorId : null,
            FromDate = today, ToDate = today.AddDays(13), PatientId = await PatientAsync(user, ct), CheckAiEnabledSpecialty = true
        }, ct);
        return slots.Where(x => active.Contains(x.DoctorId) && db.OperatingHours.IsOpen(x.SlotDate) &&
            x.SlotDate >= today && x.SlotDate <= today.AddDays(13)).OrderBy(x => x.SlotDate).ThenBy(x => x.StartTime).ThenBy(x => x.DoctorId).ThenBy(x => x.SlotId).ToList();
    }

    private async Task<List<DoctorBasicDto>> GetWizardDoctorsAsync(long? specialtyId = null, CancellationToken ct = default)
    {
        var activeDoctors = (await doctors.GetAllActiveDoctorsAsync()).ToDictionary(x => x.Id);
        var memberships = await db.DoctorSpecialties.AsNoTracking()
            .Where(x => x.Specialty.IsActive && (!specialtyId.HasValue || x.SpecialtyId == specialtyId.Value))
            .OrderByDescending(x => x.IsPrimary).ThenBy(x => x.SpecialtyId)
            .Select(x => new { x.DoctorId, x.SpecialtyId, SpecialtyName = x.Specialty.Name })
            .ToListAsync(ct);
        return memberships.Where(x => activeDoctors.ContainsKey(x.DoctorId)).Select(x =>
        {
            var doctor = activeDoctors[x.DoctorId];
            return new DoctorBasicDto
            {
                Id = doctor.Id, FullName = doctor.FullName, AcademicTitle = doctor.AcademicTitle,
                ExperienceYears = doctor.ExperienceYears, Description = doctor.Description,
                SpecialtyId = x.SpecialtyId, SpecialtyName = x.SpecialtyName
            };
        }).ToList();
    }

    private void Add(AiBookingWizardResponseDto response, BookingWizardSelection state, string label, Guid user, string session, string? hint = null) =>
        response.Options.Add(new(tokens.Issue(user, session, state, BookingWizardOperation.Pick), label, hint));
    private void Back(AiBookingWizardResponseDto response, BookingWizardSelection state, Guid user, string session)
    {
        response.CanGoBack = true;
        response.BackToken = tokens.Issue(user, session, state, BookingWizardOperation.Back);
    }
    private static AiBookingWizardResponseDto Error(string code, string message) => new()
    { Step = "error", Title = "Không thể tiếp tục", Message = message, AssistantMode = "Clarifying", ErrorCode = code };
}
