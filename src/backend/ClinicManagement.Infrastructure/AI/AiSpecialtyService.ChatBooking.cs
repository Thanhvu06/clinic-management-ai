using System.Globalization;
using ClinicManagement.Application.AI.DTOs;
using ClinicManagement.Application.AI.Interfaces;
using ClinicManagement.Application.AI.Tools;
using ClinicManagement.Application.Appointments.Interfaces;
using ClinicManagement.Application.Common.Exceptions;
using ClinicManagement.Application.Doctors.DTOs;
using ClinicManagement.Application.Schedules;
using ClinicManagement.Infrastructure.AI.ChatBooking;
using ClinicManagement.Infrastructure.AI.FollowUp;
using ClinicManagement.Infrastructure.Appointments;
using Microsoft.EntityFrameworkCore;

namespace ClinicManagement.Infrastructure.AI;

/// <summary>
/// New bookings typed in patient chat ("đặt lịch thứ 2 tuần sau", then "buổi chiều", then "bác sĩ nào cũng được").
/// The steps are kept server-side for the session; every slot is re-checked by the shared review issuer
/// and the booking itself is still created only by the existing confirmation endpoint.
/// </summary>
public partial class AiSpecialtyService
{
    private const string GeneralSpecialtyCode = "SP01";
    private const string DefaultChatBookingReason = "Khám tổng quát";
    private const int MaxListedChatSlots = 6;

    private PatientChatBookingState? _chatBooking;
    private PatientChatBookingState? _chatBookingPaused;
    private PatientChatBookingState? _chatBookingOpened;

    private async Task<AiChatResponseDto?> ResolveChatBookingAsync(AiChatRequestDto request, string message, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(request.Intent) || request.HasOpenBookingWizard || _currentUserService.UserId is null ||
            string.IsNullOrWhiteSpace(request.SessionId)) return null;
        var state = await PatientChatBookingStore.LoadVisibleAsync(_dbContext, request.SessionId, _currentUserService.UserId,
            _dateTimeProvider.UtcNow, request.Context, ct);

        if (state is { Step: PatientChatBookingSteps.Slot } && request.PendingSlotId.HasValue && request.PendingDoctorId.HasValue &&
            request.PendingSpecialtyId.HasValue)
            return await PickChatSlotAsync(request, state, request.PendingSpecialtyId.Value, request.PendingDoctorId.Value, request.PendingSlotId.Value, ct);
        // A draft from another flow (doctor or slot buttons) keeps that flow; the listing's own draft comes back with later turns.
        var ownDraft = state is not null && (!request.PendingSpecialtyId.HasValue || request.PendingSpecialtyId == state.SpecialtyId);
        if (!ownDraft && (request.PendingSpecialtyId.HasValue || request.PendingSlotId.HasValue)) return null;
        if (PatientChatBookingIntent.IsCancelOrExisting(message) || state is null && PatientChatBookingIntent.IsChange(message)) return null;

        var parsed = PatientBookingDateParser.Parse(message, _dateTimeProvider.VietnamNow);
        var startsNew = PatientChatBookingIntent.HasBookingVerb(message) && !AiBookingWizardText.IsQuestion(message);
        if (state is null)
        {
            if (!startsNew) return null;
            if (!parsed.HasAny)
            {
                // A plain "đặt lịch khám" keeps its usual reply; a short answer on the next turn continues from it.
                _chatBookingOpened = new PatientChatBookingState
                {
                    DraftId = $"draft_{Guid.NewGuid():N}", SpecialtyId = await NamedChatSpecialtyAsync(message, ct) ?? 0
                };
                return null;
            }
            state = new PatientChatBookingState { DraftId = $"draft_{Guid.NewGuid():N}" };
        }
        else if (startsNew)
        {
            state = new PatientChatBookingState { DraftId = state.DraftId ?? $"draft_{Guid.NewGuid():N}" };
        }
        else if (PatientChatBookingIntent.WantsToStop(message))
        {
            return ChatBookingReply("BookingStopped", "Mình đã dừng việc đặt lịch. Khi cần, bạn chỉ cần nhắn \"đặt lịch\" kèm ngày muốn khám nhé.", request);
        }

        var specialty = await NamedChatSpecialtyAsync(message, ct);
        var anyDoctor = PatientChatBookingIntent.WantsAnyDoctor(message);
        var anySpecialty = anyDoctor || PatientChatBookingIntent.WantsAnySpecialty(message);
        var anyPart = PatientChatBookingIntent.WantsAnyPart(message);
        var slotTime = state.Step == PatientChatBookingSteps.Slot && parsed.Time.HasValue && parsed.Status == BookingDateStatus.None;
        var answers = startsNew || parsed.HasAny || specialty is not null || anySpecialty || anyPart;
        if (!answers || (!startsNew && AiBookingWizardText.IsQuestion(message)))
        {
            // A clear change of topic is answered by the normal flow; a full booking keeps its place with a reminder.
            if (state.Step != PatientChatBookingSteps.Start) _chatBookingPaused = state;
            return null;
        }

        AiChatResponseDto reply;
        if (parsed.Status == BookingDateStatus.TooFar && parsed.Date is { } farDate)
        {
            var farClosed = await _dbContext.ClinicClosedDays.AsNoTracking()
                .FirstOrDefaultAsync(c => c.ClosedDate == farDate, ct);
            if (farClosed != null)
            {
                _chatBooking = state with { Step = PatientChatBookingSteps.Date, Day = 0, Earliest = false };
                return await WithChatSpecialtyLinkAsync(
                    ChatBookingReply("BookingClosedDay", ClinicClosedDayMessages.BookingBlocked(farClosed.ClosedDate, farClosed.Reason), request),
                    ct);
            }
        }
        if (parsed.Status is BookingDateStatus.Invalid or BookingDateStatus.Past or BookingDateStatus.TooFar)
        {
            state = state with { Day = 0, Earliest = false, Step = PatientChatBookingSteps.Date };
            state = Merge(state, parsed with { Status = BookingDateStatus.None }, specialty, anySpecialty, anyPart);
            reply = await RejectChatDateAsync(request, state, parsed, ct);
        }
        else
        {
            state = Merge(state, parsed, specialty, anySpecialty, anyPart);
            if (slotTime) state = state with { TimeMinutes = parsed.Time!.Value.Hour * 60 + parsed.Time.Value.Minute };
            reply = await NextChatBookingStepAsync(request, state, slotTime, ct);
        }
        return await WithChatSpecialtyLinkAsync(reply, ct);
    }

    // A named specialty stays visible with the usual link to the booking page, so the patient can also finish there.
    private async Task<AiChatResponseDto> WithChatSpecialtyLinkAsync(AiChatResponseDto reply, CancellationToken ct)
    {
        if (_chatBooking is not { SpecialtyId: > 0 } kept || reply.SpecialtySuggestions.Count > 0 ||
            reply.Actions.Any(a => a.Type is AiActionTypes.ConfirmBooking or AiActionTypes.StartBooking)) return reply;
        var specialty = await _dbContext.Specialties.AsNoTracking().Where(s => s.Id == kept.SpecialtyId && s.IsActive && s.AiEnabled)
            .Select(s => new { s.Id, s.SpecialtyCode, s.Name }).FirstOrDefaultAsync(ct);
        if (specialty is null) return reply;
        reply.SpecialtySuggestions.Add(new AiSpecialtySuggestionDto
        {
            SpecialtyId = specialty.Id, SpecialtyCode = specialty.SpecialtyCode, SpecialtyName = specialty.Name, Rank = 1,
            Reason = "Chuyên khoa bạn chọn khi đặt lịch."
        });
        reply.Actions.Add(new AiActionDto
        {
            Id = $"act-chat-book-{specialty.SpecialtyCode}", Type = AiActionTypes.StartBooking, Label = $"Đặt lịch {specialty.Name} trên trang đặt khám",
            Style = "secondary", RequiresAuthentication = false, RequiresConfirmation = false,
            Payload = new AiActionPayloadDto
            {
                SpecialtyId = specialty.Id, SpecialtyCode = specialty.SpecialtyCode, SpecialtyName = specialty.Name,
                TargetUrl = $"{SafeRoutes.BookAppointment}?specialtyId={specialty.Id}"
            }
        });
        return reply;
    }

    private static PatientChatBookingState Merge(PatientChatBookingState state, BookingDateRequest parsed, long? specialty, bool anySpecialty, bool anyPart)
    {
        if (parsed.Status == BookingDateStatus.Valid) state = state with { Day = parsed.Date!.Value.DayNumber, Earliest = false };
        if (parsed.Earliest && parsed.Status == BookingDateStatus.None) state = state with { Earliest = true, Day = 0 };
        if (parsed.Time is { } time) state = state with { TimeMinutes = time.Hour * 60 + time.Minute };
        if (parsed.Part != BookingDayPart.None) state = state with { Part = parsed.Part };
        if (anyPart) state = state with { PartAsked = true, Part = BookingDayPart.None, TimeMinutes = -1 };
        if (specialty is { } id) state = state with { SpecialtyId = id, AnySpecialty = false };
        else if (anySpecialty && state.SpecialtyId == 0) state = state with { AnySpecialty = true };
        return state;
    }

    private async Task<AiChatResponseDto> NextChatBookingStepAsync(AiChatRequestDto request, PatientChatBookingState state, bool pickTypedTime, CancellationToken ct)
    {
        if (state.Date is { } requestedDay)
        {
            var closedDay = await _dbContext.ClinicClosedDays.AsNoTracking()
                .FirstOrDefaultAsync(c => c.ClosedDate == requestedDay, ct);
            if (closedDay != null)
            {
                _chatBooking = state with { Step = PatientChatBookingSteps.Date, Day = 0, Earliest = false };
                return ChatBookingReply(
                    "BookingClosedDay",
                    ClinicClosedDayMessages.BookingBlocked(closedDay.ClosedDate, closedDay.Reason),
                    request);
            }
        }

        var dayText = state.Date is { } day ? $" ngày {PatientBookingDateParser.Label(day)}" : "";
        if (state.Day == 0 && !state.Earliest)
        {
            _chatBooking = state with { Step = PatientChatBookingSteps.Date };
            return ChatBookingReply("BookingAskDate",
                "Bạn muốn đặt lịch khám ngày nào? Ví dụ: ngày mai, thứ 2 tuần sau, 15/12 hoặc \"lịch sớm nhất\".", request);
        }
        if (state.Part == BookingDayPart.None && state.TimeMinutes < 0 && !state.PartAsked && !state.Earliest)
        {
            _chatBooking = state with { Step = PatientChatBookingSteps.Part, PartAsked = true };
            return ChatBookingReply("BookingAskDayPart",
                $"Mình ghi nhận bạn muốn đặt lịch khám mới{dayText}. Bạn muốn khám buổi sáng hay buổi chiều?", request);
        }

        var specialty = await ChatSpecialtyAsync(state, ct);
        if (specialty is null)
        {
            _chatBooking = state with { Step = PatientChatBookingSteps.Specialty };
            var when = (dayText + (state.Part != BookingDayPart.None ? $", {AiBookingWizardPreference.Label(state.Part)}" : "")).Trim();
            return ChatBookingReply("BookingAskSpecialty",
                $"Đã ghi nhận{(when.Length > 0 ? $" {when.TrimStart(',', ' ')}" : " yêu cầu đặt lịch")}. Bạn muốn khám chuyên khoa nào (ví dụ Nội tổng quát, Nhi khoa, Da liễu)? " +
                "Nếu chưa rõ, bạn có thể trả lời \"bác sĩ nào cũng được\" để mình tìm lịch khám Nội tổng quát.", request);
        }
        state = state with { SpecialtyId = specialty.Value.Id };
        return await ListChatSlotsAsync(request, state, specialty.Value.Id, specialty.Value.Name, pickTypedTime, ct);
    }

    private async Task<AiChatResponseDto> ListChatSlotsAsync(AiChatRequestDto request, PatientChatBookingState state, long specialtyId,
        string specialtyName, bool pickTypedTime, CancellationToken ct)
    {
        var today = _dateTimeProvider.VietnamToday;
        var now = _dateTimeProvider.VietnamTime;
        var slots = (await ChatSlotsAsync(specialtyId, ct)).Where(slot => slot.SlotDate > today || slot.StartTime > now).ToList();
        if (slots.Count == 0)
        {
            _chatBooking = state with { Step = PatientChatBookingSteps.Date, Day = 0, Earliest = false };
            var none = ChatBookingReply("BookingNoSlots",
                $"Chuyên khoa {specialtyName} hiện không còn lịch trống trong {PatientBookingDateParser.WindowDays} ngày tới. Bạn có thể chọn chuyên khoa khác hoặc liên hệ lễ tân để được hỗ trợ.", request);
            none.Actions.Add(await CreateContactReceptionActionAsync(ct));
            return none;
        }

        var inPart = slots.Where(slot => AiBookingWizardPreference.Matches(state.Part, slot.StartTime)).ToList();
        var pool = inPart.Count > 0 ? inPart : slots;
        var partLabel = inPart.Count > 0 ? AiBookingWizardPreference.Label(state.Part) : "";
        var wanted = state.Date ?? today;
        var day = pool.Where(slot => slot.SlotDate >= wanted).Select(slot => slot.SlotDate).DefaultIfEmpty(pool[^1].SlotDate).Min();
        if (!state.Earliest && state.Date is { } requested && !pool.Any(slot => slot.SlotDate == requested))
            day = pool.Select(slot => slot.SlotDate).OrderBy(date => Math.Abs(date.DayNumber - requested.DayNumber)).ThenBy(date => date).First();
        var daySlots = pool.Where(slot => slot.SlotDate == day).ToList();
        if (state.Time is { } time)
        {
            var exact = daySlots.Where(slot => slot.StartTime == time).ToList();
            if (pickTypedTime && exact.Count == 1)
                return await PickChatSlotAsync(request, state, specialtyId, exact[0].DoctorId, exact[0].SlotId, ct);
            daySlots = daySlots.OrderBy(slot => Math.Abs((slot.StartTime - time).TotalMinutes)).ThenBy(slot => slot.StartTime).ToList();
        }
        var shown = daySlots.Take(MaxListedChatSlots).OrderBy(slot => slot.StartTime).ThenBy(slot => slot.DoctorId).ToList();
        var names = await _dbContext.Doctors.AsNoTracking().Where(d => shown.Select(s => s.DoctorId).Contains(d.Id))
            .Select(d => new { d.Id, d.AcademicTitle, Name = _dbContext.Users.Where(u => u.Id == d.UserId).Select(u => u.FullName).FirstOrDefault() })
            .ToDictionaryAsync(x => x.Id, x => FormatDoctorName(x.AcademicTitle, x.Name), ct);

        var dayLabel = PatientBookingDateParser.Label(day);
        var partText = partLabel.Length > 0 ? $" {partLabel}" : "";
        string intro;
        if (state.Date is { } asked && asked != day)
        {
            var askedClosed = await _dbContext.ClinicClosedDays.AsNoTracking()
                .FirstOrDefaultAsync(c => c.ClosedDate == asked, ct);
            intro = askedClosed != null
                ? $"{ClinicClosedDayMessages.BookingBlocked(askedClosed.ClosedDate, askedClosed.Reason)} Ngày gần nhất còn trống là {dayLabel}:"
                : $"Ngày {PatientBookingDateParser.Label(asked)} không còn lịch trống{partText} khoa {specialtyName}. Ngày gần nhất còn trống là {dayLabel}:";
        }
        else if (state.Part != BookingDayPart.None && partLabel.Length == 0)
            intro = $"Khoa {specialtyName} không còn lịch {AiBookingWizardPreference.Label(state.Part)} trong {PatientBookingDateParser.WindowDays} ngày tới. Các khung giờ còn trống ngày {dayLabel}:";
        else
            intro = $"Các khung giờ còn trống{partText} ngày {dayLabel}, khoa {specialtyName}:";
        if (state.Time is { } typed && !daySlots.Any(slot => slot.StartTime == typed))
            intro = $"Không có khung giờ {typed.ToString("HH:mm", CultureInfo.InvariantCulture)} trống. " + intro;

        var version = ResolveDraftVersion(request.DraftVersion, hasSubstantiveChanges: true);
        var sessionId = request.SessionId!.Trim();
        var draftId = state.DraftId ?? $"draft_{Guid.NewGuid():N}";
        var response = ChatBookingReply("BookingSlotsListed", intro + "\nBấm chọn một khung giờ để xem lại thông tin trước khi xác nhận.", request);
        response.BookingDraft = new AiBookingDraftDto
        {
            DraftId = draftId, SessionId = sessionId, SpecialtyId = specialtyId, SpecialtyName = specialtyName,
            SlotDate = day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), IsComplete = false, Version = version
        };
        response.DraftId = draftId;
        foreach (var slot in shown)
        {
            var doctorName = names.TryGetValue(slot.DoctorId, out var name) ? name : null;
            response.Actions.Add(new AiActionDto
            {
                Id = $"act-chat-slot-{slot.SlotId}", Type = AiActionTypes.SelectSlot, Style = "secondary",
                Label = $"{slot.StartTime.ToString("HH:mm", CultureInfo.InvariantCulture)} – {slot.EndTime.ToString("HH:mm", CultureInfo.InvariantCulture)}{(doctorName is null ? "" : $" · {doctorName}")}",
                RequiresAuthentication = true, RequiresConfirmation = false, DraftVersion = version,
                Payload = new AiActionPayloadDto
                {
                    SpecialtyId = specialtyId, SpecialtyName = specialtyName, DoctorId = slot.DoctorId, DoctorName = doctorName,
                    SlotId = slot.SlotId, SlotDate = slot.SlotDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    StartTime = slot.StartTime.ToString("HH:mm", CultureInfo.InvariantCulture), EndTime = slot.EndTime.ToString("HH:mm", CultureInfo.InvariantCulture),
                    DraftVersion = version
                }
            });
        }
        response.Actions = response.Actions.Where(action => AiActionValidator.Validate(action, out _)).ToList();

        var touch = await _snapshotStore.TouchSessionAsync(sessionId, _currentUserService.UserId, draftId, version, facilityId: null, cancellationToken: ct);
        if (!touch.IsAccepted) return BuildSessionFailureResponse(request, touch);
        var snapshot = await _snapshotStore.CreateSnapshotAsync(new CreateSnapshotRequest
        {
            UserId = _currentUserService.UserId, SessionId = sessionId, DraftId = draftId, DraftVersion = version,
            SpecialtyId = specialtyId, SlotDate = response.BookingDraft.SlotDate,
            DoctorIds = shown.Select(slot => slot.DoctorId).Distinct().ToList(), SlotIds = shown.Select(slot => slot.SlotId).ToList()
        }, ct);
        response.ContextSnapshotId = snapshot.SnapshotId;
        _chatBooking = state with { Step = PatientChatBookingSteps.Slot, Day = day.DayNumber, Earliest = false, DraftId = draftId };
        return WithDraftVersionSync(response, version);
    }

    private async Task<AiChatResponseDto> PickChatSlotAsync(AiChatRequestDto request, PatientChatBookingState state, long specialtyId, long doctorId,
        long slotId, CancellationToken ct)
    {
        var version = request.DraftVersion is >= 1 ? request.DraftVersion.Value : 1;
        var draftId = request.DraftId is { Length: > 0 } requestDraft ? requestDraft.Trim() : state.DraftId ?? $"draft_{Guid.NewGuid():N}";
        var patientId = await _dbContext.Patients.AsNoTracking().Where(p => p.UserId == _currentUserService.UserId)
            .Select(p => (long?)p.Id).FirstOrDefaultAsync(ct);
        var slot = await _availabilityPolicy.EvaluateSlotAvailabilityAsync(new SlotAvailabilityRequest
        {
            SlotId = slotId, DoctorId = doctorId, SpecialtyId = specialtyId, PatientId = patientId, CheckAiEnabledSpecialty = true
        }, ct);
        var facilities = slot.IsAvailable ? await AppointmentFacilityResolver.GetEligibleAsync(_dbContext, doctorId, specialtyId, ct) : [];
        var facility = AppointmentFacilityResolver.DefaultFor(facilities) ?? facilities.OrderBy(f => f.Id).FirstOrDefault();
        var specialty = await _dbContext.Specialties.AsNoTracking().Where(s => s.Id == specialtyId).Select(s => s.Name).FirstOrDefaultAsync(ct);
        var draft = new AiBookingDraftDto
        {
            DraftId = draftId, SessionId = request.SessionId, Version = version, SpecialtyId = specialtyId,
            SpecialtyName = slot.SpecialtyName ?? specialty, DoctorId = doctorId,
            DoctorName = slot.DoctorName is { } doctor ? FormatDoctorName(slot.AcademicTitle, doctor) : null, SlotId = slotId,
            FacilityId = facility?.Id, FacilityName = facility?.Name,
            Reason = AiActionValidator.IsValidBookingReason(request.Reason) ? request.Reason!.Trim() : DefaultChatBookingReason
        };
        var response = ChatBookingReply("PendingConfirmation", "", request);
        response.BookingDraft = draft;
        // The pick must be one of the slots this booking listed; the review then gets its own one-slot snapshot, as in the wizard.
        var listed = string.IsNullOrWhiteSpace(request.ContextSnapshotId) ? null : await _snapshotStore.ValidateSnapshotAsync(new ValidateSnapshotRequest
        {
            SnapshotId = request.ContextSnapshotId, CurrentUserId = _currentUserService.UserId, CurrentSessionId = request.SessionId,
            CurrentDraftId = draftId, CurrentDraftVersion = version, CurrentSpecialtyId = specialtyId, NowUtc = _dateTimeProvider.UtcNow
        }, ct);
        string? failure = null;
        if (listed is not { IsValid: true, Snapshot: { } shown } || !shown.SlotIds.Contains(slotId) || !shown.DoctorIds.Contains(doctorId))
            failure = listed?.ErrorMessage ?? "Khung giờ này không nằm trong danh sách vừa hiển thị.";
        else if (!slot.IsAvailable)
            failure = slot.FailureReason ?? "Khung giờ này vừa không còn khả dụng.";
        else if (facility is null)
            failure = "Bác sĩ không có cơ sở phù hợp còn hoạt động cho chuyên khoa này.";
        else if (!await TryAttachPersistedConfirmationAsync(request, response, draft, request.SessionId!, draftId, version, null, ct, slot) ||
                 !response.Actions.Any(a => a.Type == AiActionTypes.ConfirmBooking))
            failure = string.IsNullOrWhiteSpace(response.Message) ? "Không thể xác nhận khung giờ này." : response.Message;
        if (failure is not null)
        {
            var retry = await ListChatSlotsAsync(request, state with { TimeMinutes = -1 }, specialtyId, specialty ?? "", pickTypedTime: false, ct);
            retry.Message = retry.Reply = $"{failure} {retry.Message}".Trim();
            return retry;
        }
        response.Message = response.Reply = $"{response.Message}\nKhám {draft.SpecialtyName} với {draft.DoctorName} ngày {AiDisplayText.Date(draft.SlotDate)} " +
            $"({AiDisplayText.Time(draft.StartTime)} – {AiDisplayText.Time(draft.EndTime)}), lý do: {draft.Reason}.";
        response.Actions = response.Actions.Where(action => AiActionValidator.Validate(action, out _)).ToList();
        _chatBooking = null;
        return WithDraftVersionSync(response, version);
    }

    private async Task<AiChatResponseDto> RejectChatDateAsync(AiChatRequestDto request, PatientChatBookingState state, BookingDateRequest parsed, CancellationToken ct)
    {
        _chatBooking = state;
        var today = _dateTimeProvider.VietnamToday;
        var last = today.AddDays(PatientBookingDateParser.WindowDays - 1);
        if (parsed.Status == BookingDateStatus.Invalid)
            return ChatBookingReply("BookingDateInvalid",
                $"Ngày {parsed.InvalidText} không tồn tại trên lịch nên mình chưa thể đặt lịch. Bạn muốn khám ngày nào? Ví dụ: ngày mai, thứ 2 tuần sau hoặc {today.AddDays(1).ToString("dd/MM", CultureInfo.InvariantCulture)}.", request);
        if (parsed.Status == BookingDateStatus.TooFar)
            return ChatBookingReply("BookingDateTooFar",
                $"Ngày {PatientBookingDateParser.Label(parsed.Date!.Value)} vượt quá giới hạn đặt lịch qua trợ lý: chỉ nhận lịch trong {PatientBookingDateParser.WindowDays} ngày tới " +
                $"(từ {today.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)} đến {last.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}). Bạn chọn giúp một ngày trong khoảng này nhé.", request);

        var what = parsed.PastTime
            ? $"khung giờ {(parsed.Time is { } t ? t.ToString("HH:mm", CultureInfo.InvariantCulture) : AiBookingWizardPreference.Label(parsed.Part))} hôm nay ({today.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}) đã qua"
            : $"ngày {PatientBookingDateParser.Label(parsed.Date!.Value)} đã qua";
        var nearest = await NearestChatSlotDayAsync(state, ct);
        var hint = nearest is { } next ? $" Ngày gần nhất còn lịch trống là {PatientBookingDateParser.Label(next)}." : "";
        return ChatBookingReply("BookingDatePast", $"Xin lỗi, {what} nên không thể đặt lịch.{hint} Bạn muốn đặt ngày nào?", request);
    }

    private async Task<DateOnly?> NearestChatSlotDayAsync(PatientChatBookingState state, CancellationToken ct)
    {
        var today = _dateTimeProvider.VietnamToday;
        var now = _dateTimeProvider.VietnamTime;
        var ids = state.SpecialtyId > 0 ? [state.SpecialtyId]
            : await _dbContext.Specialties.AsNoTracking().Where(s => s.IsActive && s.AiEnabled).OrderBy(s => s.Id).Select(s => s.Id).ToListAsync(ct);
        DateOnly? best = null;
        foreach (var id in ids)
        {
            var first = (await ChatSlotsAsync(id, ct)).Where(slot => slot.SlotDate > today || slot.StartTime > now)
                .Select(slot => (DateOnly?)slot.SlotDate).FirstOrDefault();
            if (first is { } day && (best is null || day < best)) best = day;
            if (best == today) break;
        }
        return best;
    }

    private async Task<List<AvailableSlotDto>> ChatSlotsAsync(long specialtyId, CancellationToken ct)
    {
        var today = _dateTimeProvider.VietnamToday;
        var last = today.AddDays(PatientBookingDateParser.WindowDays - 1);
        var patientId = await _dbContext.Patients.AsNoTracking().Where(p => p.UserId == _currentUserService.UserId)
            .Select(p => (long?)p.Id).FirstOrDefaultAsync(ct);
        List<AvailableSlotDto> slots;
        try
        {
            slots = await _availabilityPolicy.GetAvailableSlotsAsync(new BatchSlotAvailabilityRequest
            {
                SpecialtyId = specialtyId, FromDate = today, ToDate = last, PatientId = patientId, CheckAiEnabledSpecialty = true
            }, ct);
        }
        catch (BusinessException)
        {
            return [];
        }
        var doctors = await _dbContext.DoctorSpecialties.AsNoTracking()
            .Where(ds => ds.SpecialtyId == specialtyId && ds.Doctor.IsActive).Select(ds => ds.DoctorId).ToListAsync(ct);
        return slots.Where(slot => doctors.Contains(slot.DoctorId) && slot.SlotDate >= today && slot.SlotDate <= last && _dbContext.OperatingHours.IsOpen(slot.SlotDate))
            .OrderBy(slot => slot.SlotDate).ThenBy(slot => slot.StartTime).ThenBy(slot => slot.DoctorId).ThenBy(slot => slot.SlotId).ToList();
    }

    private async Task<(long Id, string Name)?> ChatSpecialtyAsync(PatientChatBookingState state, CancellationToken ct)
    {
        var enabled = _dbContext.Specialties.AsNoTracking().Where(s => s.IsActive && s.AiEnabled);
        var chosen = state.SpecialtyId > 0
            ? await enabled.Where(s => s.Id == state.SpecialtyId).Select(s => new { s.Id, s.Name }).FirstOrDefaultAsync(ct)
            : state.AnySpecialty
                ? await enabled.OrderByDescending(s => s.SpecialtyCode == GeneralSpecialtyCode).ThenBy(s => s.Id).Select(s => new { s.Id, s.Name }).FirstOrDefaultAsync(ct)
                : null;
        return chosen is null ? null : (chosen.Id, chosen.Name);
    }

    private async Task<long?> NamedChatSpecialtyAsync(string message, CancellationToken ct)
    {
        if (PatientChatBookingIntent.NamesInternalMedicine(message))
            return await _dbContext.Specialties.AsNoTracking().Where(s => s.IsActive && s.AiEnabled && s.SpecialtyCode == GeneralSpecialtyCode)
                .Select(s => (long?)s.Id).FirstOrDefaultAsync(ct);
        if (!SymptomSpecialtyRules.HasNamedSpecialty(message)) return null;
        var named = await SymptomSpecialtyRules.ApplyAsync(_dbContext, new AiChatResponseDto(), message, ct, namedOnly: true);
        return named.SpecialtySuggestions.Count == 1 ? named.SpecialtySuggestions[0].SpecialtyId : null;
    }

    private static AiChatResponseDto ChatBookingReply(string outcome, string message, AiChatRequestDto request) => new()
    {
        Message = message, Reply = message, Urgency = "ROUTINE", DialogueOutcome = outcome, PrimaryIntent = AiChatIntentTypes.StartBooking,
        AssistantStatus = "Online", ProviderStatus = "NotCalled", ProviderState = "NotCalled", ProviderWasCalled = false,
        PromptVersion = GeminiAiProvider.CurrentPromptVersion, SessionId = request.SessionId
    };

    /// <summary>
    /// Runs after every chat turn: a plain booking request opens a soft booking state, and a booking that was
    /// set aside for another question is resumed with a reminder unless a safety rule answered the turn.
    /// </summary>
    private void FinishChatBookingTurn(AiChatResponseDto response)
    {
        if (response.Urgency == "EMERGENCY" || (response.DialogueOutcome ?? "").StartsWith("Safety", StringComparison.Ordinal))
        {
            _chatBooking = null;
            return;
        }
        if (_chatBooking is null && response.BookingDraft is null && (_chatBookingOpened is not null || response.DialogueOutcome == "SemanticBooking"))
            _chatBooking = _chatBookingOpened ?? new PatientChatBookingState { DraftId = $"draft_{Guid.NewGuid():N}" };
        if (_chatBooking is not null || _chatBookingPaused is not { } paused || response.BookingDraft is not null) return;
        var question = paused.Step switch
        {
            PatientChatBookingSteps.Date => "Bạn muốn khám ngày nào?",
            PatientChatBookingSteps.Part => "Bạn muốn khám buổi sáng hay buổi chiều?",
            PatientChatBookingSteps.Specialty => "Bạn muốn khám chuyên khoa nào (hoặc \"bác sĩ nào cũng được\")?",
            _ => "Bạn chọn một khung giờ ở tin nhắn trước hoặc nhập giờ muốn khám nhé."
        };
        var day = paused.Date is { } date ? $" ngày {PatientBookingDateParser.Label(date)}" : "";
        response.Message = $"{response.Message}\n\nBạn vẫn đang đặt lịch khám{day}. {question}".TrimStart();
        response.Reply = response.Message;
        _chatBooking = paused;
    }
}
