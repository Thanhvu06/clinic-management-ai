using ClinicManagement.Domain.Entities;
using ClinicManagement.Domain.Enums;

namespace ClinicManagement.Infrastructure.Persistence.Survey;

public static partial class SurveyDatasetSeed
{
    private static readonly TimeSpan ReadAfter = TimeSpan.FromHours(24);
    // Doctors open the bell during each shift, so only confirmations from the last few hours are still unread.
    private static readonly TimeSpan DoctorReadAfter = TimeSpan.FromHours(4);

    private static async Task WriteChangeRequestsAsync(SurveyState state, CancellationToken ct)
    {
        var db = state.Db;
        foreach (var booking in state.Bookings.Where(b => b.Change.HasValue).OrderBy(b => b.ChangeAtUtc))
        {
            var request = new AppointmentChangeRequest
            {
                AppointmentId = booking.AppointmentId, RequestType = booking.Change!.Value, RequestedSlotId = booking.RequestedSlot?.Id,
                Reason = ChangeReason(booking), Status = AppointmentChangeRequestStatus.Pending, OriginalAppointmentStatus = AppointmentStatus.Confirmed,
                RequestedByUserId = booking.Patient.UserId!.Value, CreatedAt = booking.ChangeAtUtc!.Value
            };
            db.AppointmentChangeRequests.Add(request);
            await db.SaveChangesAsync(ct);
            booking.ChangeRequestId = request.Id;
        }
        db.ChangeTracker.Clear();
    }

    private static async Task WriteLeaveRequestsAsync(SurveyState state, CancellationToken ct)
    {
        (string Specialty, int Days, TimeOnly Start, TimeOnly End, string Reason)[] leaves =
        [
            ("SP05", 8, new(8, 0), new(17, 0), "Tham dự hội nghị chuyên ngành Tai Mũi Họng"),
            ("SP10", 11, new(13, 30), new(17, 0), "Đưa con đi khám sức khỏe định kỳ")
        ];
        foreach (var leave in leaves)
        {
            var doctor = state.Doctors.First(d => d.Primary.SpecialtyCode == leave.Specialty);
            var date = state.Today.AddDays(leave.Days);
            while (date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) date = date.AddDays(1);
            state.Db.DoctorLeaveRequests.Add(new DoctorLeaveRequest
            {
                DoctorId = doctor.Doctor.Id, StartDateTime = date.ToDateTime(leave.Start), EndDateTime = date.ToDateTime(leave.End),
                Reason = leave.Reason, Status = DoctorLeaveRequestStatus.Pending
            });
        }
        await state.Db.SaveChangesAsync(ct);
        state.Db.ChangeTracker.Clear();
    }

    // Mirrors the messages the booking, confirmation and change-request flows send; anything older than a day is already read.
    private static async Task WriteNotificationsAsync(SurveyState state, CancellationToken ct)
    {
        var db = state.Db;
        var now = state.Utc(state.NowVn);
        void Add(Guid user, NotificationType type, string title, string message, string route, string entityType, long entityId,
            string dedupe, DateTime createdAt)
        {
            var read = now - createdAt > (state.Doctors.Any(d => d.UserId == user) ? DoctorReadAfter : ReadAfter);
            db.Notifications.Add(new Notification
            {
                UserId = user, Type = type, Title = title, Message = message, Route = route, RelatedEntityType = entityType,
                RelatedEntityId = entityId.ToString(), DedupeKey = dedupe, CreatedAtUtc = createdAt, IsRead = read,
                ReadAtUtc = read ? createdAt.AddHours(2) : null
            });
        }

        foreach (var booking in state.Bookings.OrderBy(b => b.CreatedAtUtc))
        {
            var id = booking.AppointmentId;
            var when = $"ngày {booking.Slot.SlotDate:dd/MM/yyyy} lúc {booking.Slot.StartTime:HH\\:mm}";
            if (booking.Status == AppointmentStatus.Pending)
            {
                if (booking.Patient.UserId is { } patientUser)
                    Add(patientUser, NotificationType.Appointment, "Đặt lịch khám thành công",
                        $"Lịch khám #{booking.ShortCode} {when} đã được gửi, đang chờ phòng khám xác nhận.",
                        "/patient/appointments", "Appointment", id, $"appt_booked_pat_{id}", booking.CreatedAtUtc);
                foreach (var receptionist in state.Receptionists)
                    Add(receptionist, NotificationType.Appointment, "Lịch khám mới chờ xử lý",
                        $"Bệnh nhân đã đặt lịch khám #{booking.ShortCode} ngày {booking.Slot.SlotDate:dd/MM/yyyy}.",
                        "/reception/appointments", "Appointment", id, $"appt_booked_rec_{id}_{receptionist}", booking.CreatedAtUtc);
                continue;
            }
            if (booking.Patient.UserId is { } user)
                Add(user, NotificationType.Appointment, "Lịch khám đã được xác nhận", $"Lịch khám #{booking.ShortCode} {when} đã được xác nhận.",
                    "/patient/appointments", "Appointment", id, $"appt_confirmed_pat_{id}", booking.ConfirmedAtUtc!.Value);
            if (!booking.IsHistory && booking.Status != AppointmentStatus.CheckedIn)
                Add(booking.Doctor.UserId, NotificationType.Appointment, "Lịch khám đã được xác nhận",
                    $"Lịch khám #{booking.ShortCode} ngày {booking.Slot.SlotDate:dd/MM/yyyy} đã được xác nhận.",
                    $"/doctor/appointments/{id}", "Appointment", id, $"appt_confirmed_doc_{id}_{booking.Doctor.UserId}", booking.ConfirmedAtUtc!.Value);
            if (booking.Change is { } change)
            {
                var reschedule = change == AppointmentChangeRequestType.Reschedule;
                foreach (var receptionist in state.Receptionists)
                    Add(receptionist, NotificationType.AppointmentChangeRequest, reschedule ? "Yêu cầu dời lịch khám mới" : "Yêu cầu hủy lịch khám mới",
                        $"Bệnh nhân yêu cầu {(reschedule ? "dời" : "hủy")} lịch khám #{booking.ShortCode}.", "/reception/change-requests",
                        "AppointmentChangeRequest", booking.ChangeRequestId,
                        $"{(reschedule ? "chg_req_resched" : "chg_req_cancel")}_{booking.ChangeRequestId}_{receptionist}", booking.ChangeAtUtc!.Value);
            }
        }
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
    }
}
