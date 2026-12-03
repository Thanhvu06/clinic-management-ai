using ClinicManagement.Domain.Entities;
using ClinicManagement.Domain.Enums;
using ClinicManagement.Infrastructure.Common;
using Microsoft.EntityFrameworkCore;

namespace ClinicManagement.Infrastructure.Persistence.Survey;

public static partial class SurveyDatasetSeed
{
    internal const int AuditedVisits = 12;

    // Same actions and wording as the live booking, reception, consultation and billing flows, for a sample of
    // finished visits spread over the history plus today's open requests.
    private static async Task WriteAuditLogsAsync(SurveyState state, CancellationToken ct)
    {
        var db = state.Db;
        var completed = state.Bookings.Where(b => b.Status == AppointmentStatus.Completed && b.InvoiceId != 0)
            .OrderBy(b => b.SlotStartVn).ToList();
        var sample = Enumerable.Range(0, Math.Min(AuditedVisits, completed.Count))
            .Select(i => completed[i * completed.Count / Math.Min(AuditedVisits, completed.Count)]).ToList();
        var visitIds = sample.Select(b => b.VisitId).ToList();
        var invoiceIds = sample.Select(b => b.InvoiceId).ToList();
        var visitCodes = await db.PatientVisits.AsNoTracking().Where(v => visitIds.Contains(v.Id)).ToDictionaryAsync(v => v.Id, v => v.ShortCode ?? v.VisitCode, ct);
        var invoices = await db.Invoices.AsNoTracking().Include(i => i.Payments).Where(i => invoiceIds.Contains(i.Id)).ToDictionaryAsync(i => i.Id, ct);

        void Log(Guid? user, string action, string entity, string entityId, string description, DateTime at) =>
            db.SystemAuditLogs.Add(new SystemAuditLog
            {
                UserId = user, Action = action, EntityName = entity, EntityId = entityId, Description = description, CreatedAt = at
            });
        void Booked(SurveyBooking b) => Log(b.Patient.UserId ?? state.Reception, UserActionAudit.CreateAppointment, nameof(Appointment),
            b.AppointmentId.ToString(), $"Đặt lịch hẹn {b.ShortCode}", b.CreatedAtUtc);

        foreach (var booking in sample)
        {
            var receptionist = state.Receptionists[booking.Slot.Id % state.Receptionists.Length];
            var visitCode = visitCodes[booking.VisitId];
            var invoice = invoices[booking.InvoiceId];
            var payment = invoice.Payments.Single();
            Booked(booking);
            Log(receptionist, UserActionAudit.ConfirmAppointment, nameof(Appointment), booking.AppointmentId.ToString(),
                $"Xác nhận lịch hẹn {booking.ShortCode}", booking.ConfirmedAtUtc!.Value);
            Log(receptionist, UserActionAudit.CheckInPatient, nameof(Appointment), booking.AppointmentId.ToString(),
                $"Tiếp nhận bệnh nhân (lượt khám {visitCode}, STT {booking.QueueNumber}) theo lịch hẹn {booking.ShortCode}", booking.CheckedInAtUtc!.Value);
            Log(booking.Doctor.UserId, "COMPLETE_CONSULTATION", nameof(PatientVisit), booking.VisitId.ToString(),
                $"Bác sĩ hoàn tất khám lượt {visitCode}", booking.CompletedAtUtc!.Value);
            Log(invoice.CreatedByUserId, "CREATE_INVOICE", nameof(Invoice), invoice.Id.ToString(),
                $"Lập hóa đơn #{invoice.ShortCode} cho lịch hẹn #{booking.ShortCode} ({BusinessDisplay.Money(invoice.TotalAmount)})", invoice.CreatedAtUtc);
            Log(payment.ReceivedByUserId, "PROCESS_PAYMENT", nameof(Payment), payment.PaymentCode,
                $"Thu tiền hóa đơn #{invoice.ShortCode}: {BusinessDisplay.Money(payment.Amount)} ({(payment.Method == PaymentMethod.Cash ? "Tiền mặt" : "Chuyển khoản")})",
                payment.ReceivedAtUtc);
        }
        foreach (var booking in state.Bookings.Where(b => b.Status == AppointmentStatus.Pending)) Booked(booking);
        foreach (var booking in state.Bookings.Where(b => b.Change.HasValue))
        {
            var reschedule = booking.Change == AppointmentChangeRequestType.Reschedule;
            Log(booking.Patient.UserId, reschedule ? UserActionAudit.RequestAppointmentReschedule : UserActionAudit.RequestAppointmentCancellation,
                nameof(Appointment), booking.AppointmentId.ToString(),
                $"{(reschedule ? "Gửi yêu cầu đổi lịch hẹn" : "Gửi yêu cầu hủy lịch hẹn")} {booking.ShortCode}", booking.ChangeAtUtc!.Value);
        }
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
    }
}
