using ClinicManagement.Application.Appointments.Interfaces;
using ClinicManagement.Application.Authentication.Interfaces;
using ClinicManagement.Application.Common.Constants;
using ClinicManagement.Application.Common.Interfaces;
using ClinicManagement.Application.Notifications.DTOs;
using ClinicManagement.Application.Notifications.Interfaces;
using ClinicManagement.Domain.Enums;
using ClinicManagement.Infrastructure.Common;
using ClinicManagement.Infrastructure.Persistence;
using ClinicManagement.Infrastructure.Pharmacy;
using Microsoft.EntityFrameworkCore;

namespace ClinicManagement.Infrastructure.Notifications;

public sealed class WorkReminderService(
    AppDbContext db, ICurrentUserService user, IDateTimeProvider clock,
    IReceptionService reception, IChangeRequestService changes) : IWorkReminderService
{
    public async Task<IReadOnlyList<WorkReminder>> GetAsync(string role, CancellationToken ct)
    {
        var reminders = role switch
        {
            RoleNames.Receptionist => await ReceptionAsync(),
            RoleNames.Doctor => await DoctorAsync(ct),
            RoleNames.Admin => await AdminAsync(ct),
            _ => []
        };
        return reminders.Where(item => item.Count > 0).ToArray();
    }

    private async Task<WorkReminder[]> ReceptionAsync()
    {
        var pending = await reception.GetAppointmentsAsync(nameof(AppointmentStatus.Pending), null, null, null, 1, 3);
        var requests = await changes.GetAllChangeRequestsAsync(null, nameof(AppointmentChangeRequestStatus.Pending), 1, 1);
        var now = clock.VietnamNow;
        var details = pending.Items.Select(a => new WorkReminderDetail(
            $"{a.PatientName} · {a.AppointmentDate:dd/MM} {a.StartTime:HH\\:mm}",
            a.AppointmentDate.ToDateTime(a.StartTime) <= now
                ? $"Đã đến giờ tự hủy ({a.StartTime:HH\\:mm})"
                : $"sẽ tự hủy lúc {a.StartTime:HH\\:mm} nếu chưa xác nhận",
            $"/reception/appointments?appointmentId={a.Id}")).ToArray();
        return
        [
            new("pendingAppointments", "Lịch chờ xác nhận", pending.TotalItems, "/reception/appointments?status=Pending", details),
            new("changeRequests", "Yêu cầu đổi hoặc hủy lịch chờ xử lý", requests.TotalItems, "/reception/change-requests?status=Pending")
        ];
    }

    private async Task<WorkReminder[]> DoctorAsync(CancellationToken ct)
    {
        var doctor = await db.Doctors.AsNoTracking().FirstOrDefaultAsync(d => d.UserId == user.UserId, ct);
        if (doctor == null) return [];
        var today = clock.VietnamToday;
        var departments = await VisitDoctorAuthorizationGuard.GetUnassignedDepartmentIdsAsync(db, doctor);
        var ownVisits = db.PatientVisits.AsNoTracking().Where(v =>
            v.AppointmentId != null ? v.Appointment!.DoctorId == doctor.Id :
            v.AssignedDoctorId == doctor.Id || (v.AssignedDoctorId == null && departments.Contains(v.DepartmentId)));
        var waiting = await ownVisits.CountAsync(v => v.VisitDate == today && v.Status == VisitStatus.WaitingForDoctor, ct);
        var overdue = await ownVisits.CountAsync(v => v.VisitDate < today && v.Status == VisitStatus.InConsultation, ct)
            + await db.Appointments.CountAsync(a => a.DoctorId == doctor.Id && a.PatientVisit == null &&
                a.AppointmentDate < today && a.Status == AppointmentStatus.InConsultation, ct);
        return
        [
            new("overdueVisits", "Lượt khám quá giờ chưa hoàn tất", overdue, "/doctor/queue?filter=overdue"),
            new("todayQueue", "Người đang chờ khám hôm nay", waiting, "/doctor/queue?filter=waiting")
        ];
    }

    private async Task<WorkReminder[]> AdminAsync(CancellationToken ct)
    {
        var leaves = await db.DoctorLeaveRequests.CountAsync(r => r.Status == DoctorLeaveRequestStatus.Pending, ct);
        var stock = await db.Medicines.WithUsableStock(db, clock.VietnamToday)
            .CountAsync(s => s.Medicine.IsActive && s.Quantity <= s.Medicine.ReorderLevel, ct);
        return
        [
            new("leaveRequests", "Đơn nghỉ phép chờ duyệt", leaves, "/admin/leaves?status=Pending"),
            new("lowStock", "Thuốc sắp hết hàng", stock, "/admin/medicines?lowStock=true")
        ];
    }
}
