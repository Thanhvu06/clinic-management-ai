using ClinicManagement.Application.AI.DTOs;

namespace ClinicManagement.Infrastructure.AI;

public partial class AiSpecialtyService
{
    // A question asked while the booking wizard is open (price, opening hours) is answered, then the patient is
    // pointed back to the step left open, as the chat booking flow does with its own reminder.
    private static void AppendOpenWizardReminder(AiChatRequestDto request, AiChatResponseDto response)
    {
        if (!request.HasOpenBookingWizard || response.Urgency == "EMERGENCY" || response.BookingDraft is not null) return;
        var outcome = response.DialogueOutcome ?? "";
        if (outcome.StartsWith("Safety", StringComparison.Ordinal) || outcome.StartsWith("Booking", StringComparison.Ordinal) ||
            outcome is "DraftCancelled" or "SessionRejected" or "ClarificationRequired") return;
        var step = request.OpenBookingWizardStep switch
        {
            "specialty" => "chọn chuyên khoa",
            "doctor" => "chọn bác sĩ",
            "day" => "chọn ngày khám",
            "slot" => "chọn khung giờ",
            "facility" => "chọn cơ sở khám",
            "reason" => "nhập lý do khám",
            _ => null
        };
        var reminder = step is null
            ? "Bạn vẫn đang đặt lịch khám; khung đặt lịch bên dưới vẫn giữ bước bạn đang làm dở."
            : $"Bạn vẫn đang đặt lịch khám ở bước {step}; bạn tiếp tục ở khung đặt lịch bên dưới nhé.";
        response.Message = $"{response.Message.TrimEnd()}\n\n{reminder}";
        response.Reply = response.Message;
    }
}
