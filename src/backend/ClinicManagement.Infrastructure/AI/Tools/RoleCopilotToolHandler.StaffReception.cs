using System.Text.RegularExpressions;
using ClinicManagement.Application.AI.Conversation;
using ClinicManagement.Application.AI.Tools;
using ClinicManagement.Application.Appointments.Interfaces;
using ClinicManagement.Domain.Entities;
using ClinicManagement.Domain.Enums;
using ClinicManagement.Infrastructure.AI.Planning;
using Microsoft.EntityFrameworkCore;

namespace ClinicManagement.Infrastructure.AI.Tools;

public sealed partial class RoleCopilotToolHandler
{
    private static readonly (AppointmentStatus State, string[] Phrases)[] StaffAppointmentStatuses =
    [
        (AppointmentStatus.PendingReschedule, ["cho duyet doi lich", "cho doi lich"]),
        (AppointmentStatus.PendingCancellation, ["cho duyet huy", "cho huy lich"]),
        (AppointmentStatus.NoShow, ["vang mat", "bo hen", "no show"]),
        (AppointmentStatus.Cancelled, ["da huy", "bi huy", "cancelled"]),
        (AppointmentStatus.Pending, ["cho xac nhan", "chua xac nhan", "dang cho", "pending"]),
        (AppointmentStatus.Confirmed, ["da xac nhan", "confirmed"]),
        (AppointmentStatus.Completed, ["hoan tat", "hoan thanh", "completed"]),
        (AppointmentStatus.CheckedIn, ["da tiep nhan", "da check in", "checked in"]),
        (AppointmentStatus.InConsultation, ["dang kham", "in consultation"])
    ];

    private async Task<AiToolExecutionResult> ListReceptionAppointmentsAsync(HashSet<long> facilities, StaffCopilotPeriod period,
        string query, bool rank, bool countOnly, int page, CancellationToken ct, bool allFacilities = false)
    {
        var filters = await ResolveReceptionFiltersAsync(facilities, query, ct);
        if (filters.Error is not null) return StaffTable(period, filters.Error, []);
        var appointments = (allFacilities ? _db.Appointments.AsNoTracking() : ReceptionAppointments(facilities))
            .Where(a => a.AppointmentDate >= period.From && a.AppointmentDate <= period.To);
        if (filters.Specialties.Length > 0) appointments = appointments.Where(a => filters.Specialties.Contains(a.SpecialtyId));
        if (filters.Doctors.Length > 0) appointments = appointments.Where(a => filters.Doctors.Contains(a.DoctorId));
        var noon = new TimeOnly(12, 0);
        var evening = new TimeOnly(18, 0);
        appointments = StaffShift(query) switch
        {
            "sang" => appointments.Where(a => a.StartTime < noon),
            "chieu" => appointments.Where(a => a.StartTime >= noon && a.StartTime < evening),
            "toi" => appointments.Where(a => a.StartTime >= evening),
            _ => appointments
        };
        var unarrived = StaffCopilotLookupRouting.AsksForUnarrivedAppointments(query);
        if (unarrived) appointments = appointments.Where(a => a.Status == AppointmentStatus.Confirmed && a.PatientVisit == null);
        var statuses = StaffAppointmentStatuses.Where(s => s.Phrases.Any(p => ContainsPhrase(query, p))).Select(s => s.State).ToArray();
        if (statuses.Length > 0) appointments = appointments.Where(a => statuses.Contains(a.Status));
        else if (Regex.IsMatch(query, @"\btrang thai\b"))
            return StaffTable(period, "Hãy chọn trạng thái như chờ xác nhận, đã xác nhận, đã tiếp nhận, đã hủy hoặc vắng mặt.", []);
        var total = await appointments.CountAsync(ct);
        if (statuses is [AppointmentStatus.Pending])
            return StaffTable(period, total == 0 ? "Không có lịch chờ xác nhận." : $"Có {NumberText(total)} lịch chờ xác nhận.",
                [await ReceptionAppointmentTableAsync(appointments, page, ct, pending: true)], query, NextStaffPage(page, total),
                actions: [new("Mở trang xác nhận", "/reception/appointments")]);
        var statusText = statuses.Length == 1 ? " " + CopilotDisplayText.Localize(statuses[0].ToString())!.ToLower(Vietnamese) : "";
        var summary = unarrived
            ? total == 0 ? "Không có lịch đã xác nhận nào chưa tiếp nhận." : $"Có {NumberText(total)} lịch đã xác nhận chưa tiếp nhận."
            : total == 0 ? $"Không có lịch hẹn{statusText}." : $"Có {NumberText(total)} lịch hẹn{statusText}.";
        if (rank)
        {
            var ranking = await appointments.GroupBy(a => a.Specialty.Name)
                .Select(g => new { Name = g.Key, Count = g.Count() }).OrderByDescending(x => x.Count).ThenBy(x => x.Name).ToListAsync(ct);
            var rows = ranking.Skip(StaffOffset(page)).Take(StaffPageSize)
                .Select(x => new StaffLookupRow([x.Name, NumberText(x.Count)])).ToArray();
            if (ranking.Count > 0)
            {
                var leaders = ranking.TakeWhile(x => x.Count == ranking[0].Count).Select(x => x.Name);
                summary += $" Nhiều lịch hẹn nhất: {string.Join(", ", leaders)} ({NumberText(ranking[0].Count)}).";
            }
            return StaffTable(period, summary, [new("Xếp hạng theo chuyên khoa", ["Chuyên khoa", "Lịch hẹn"], rows)],
                query, NextStaffPage(page, ranking.Count));
        }
        if (countOnly) return await AppointmentCountAsync(period, summary, appointments, statuses.Length == 0, ct);
        return StaffTable(period, summary, [await ReceptionAppointmentTableAsync(appointments, page, ct, markOverdue: unarrived)], query, NextStaffPage(page, total));
    }

    private async Task<AiToolExecutionResult> FindReceptionAppointmentsAsync(HashSet<long> facilities, StaffCopilotPeriod period,
        string query, string patient, int page, CancellationToken ct)
    {
        var scopedAppointments = ReceptionAppointments(facilities);
        var matches = await MatchStaffPatientsAsync(_db.Patients.AsNoTracking().Where(p =>
            p.PrimaryFacilityId.HasValue && facilities.Contains(p.PrimaryFacilityId.Value) ||
            scopedAppointments.Any(a => a.PatientId == p.Id) ||
            _db.PatientVisits.Any(v => v.PatientId == p.Id && facilities.Contains(v.FacilityId))), patient, ct);
        if (matches.Count != 1) return StaffPatientChoices(period, query, page, matches, isDoctor: false);
        var match = matches[0];
        var appointments = scopedAppointments.Where(a => a.PatientId == match.Id);
        if (!period.IsDefault)
            appointments = appointments.Where(a => a.AppointmentDate >= period.From && a.AppointmentDate <= period.To);
        var total = await appointments.CountAsync(ct);
        var details = new StaffLookupTable("Thông tin hành chính", ["Mã bệnh nhân", "Họ tên", "Ngày sinh", "Số điện thoại"],
            [new([match.Code, match.Name, match.BirthDate.HasValue ? IsoDate(match.BirthDate.Value) : "—", MaskPatientPhone(match.Phone)])]);
        return StaffTable(period, $"{match.Name} ({match.Code}) có {NumberText(total)} lịch hẹn" + (period.IsDefault ? " trong hồ sơ." : "."),
            [details, await ReceptionAppointmentTableAsync(appointments, page, ct)], query, NextStaffPage(page, total),
            title: period.IsDefault ? $"Tất cả lịch hẹn của {match.Name}" : null);
    }

    private async Task<StaffLookupTable> ReceptionAppointmentTableAsync(IQueryable<Appointment> appointments, int page, CancellationToken ct, bool pending = false, bool markOverdue = false)
    {
        var now = _clock.VietnamNow;
        var today = DateOnly.FromDateTime(now);
        var items = await appointments.OrderByDescending(a => pending && a.AppointmentDate == today)
            .ThenBy(a => a.AppointmentDate).ThenBy(a => a.StartTime).ThenBy(a => a.Id)
            .Skip(StaffOffset(page)).Take(StaffPageSize)
            .Select(a => new
            {
                a.Id, Code = a.ShortCode ?? a.AppointmentCode, a.AppointmentDate, a.StartTime, a.Reason, a.Status,
                Name = a.Patient.FullName, Department = a.Specialty.Name,
                ChangeRequestId = a.ChangeRequests.Where(r => r.Status == AppointmentChangeRequestStatus.Pending &&
                    r.RequestType == AppointmentChangeRequestType.Reschedule).OrderByDescending(r => r.Id).Select(r => (long?)r.Id).FirstOrDefault(),
                Doctor = _db.Users.Where(u => u.Id == a.Doctor.UserId).Select(u => u.FullName).FirstOrDefault()
            }).ToListAsync(ct);
        return new("Lịch hẹn", ["Ngày", "Giờ", "Mã", "Bệnh nhân", "Chuyên khoa", "Bác sĩ", "Lý do khám", "Trạng thái"],
            items.Select(a => new StaffLookupRow(
                [IsoDate(a.AppointmentDate), Time(a.StartTime), a.Code, a.Name, a.Department, a.Doctor ?? "—", a.Reason ?? "—",
                    pending && a.AppointmentDate == today ? $"Chờ xác nhận · tự hủy lúc {Time(a.StartTime)}" :
                        markOverdue && a.AppointmentDate.ToDateTime(a.StartTime) < now ? "Đã xác nhận · Quá giờ hẹn" :
                        CopilotDisplayText.Localize(a.Status.ToString())!], ReceptionAppointmentActions(a.Id, a.Status, a.AppointmentDate, a.ChangeRequestId))
                { Reference = a.Code }).ToArray());
    }

    private StaffLookupAction[] ReceptionAppointmentActions(long id, AppointmentStatus status, DateOnly day, long? changeRequestId)
    {
        var link = $"/reception/appointments?appointmentId={id}";
        return status switch
        {
            AppointmentStatus.Pending => [new("Xác nhận", link)],
            AppointmentStatus.Confirmed when day == _clock.VietnamToday => [new("Tiếp nhận", link)],
            AppointmentStatus.PendingReschedule when changeRequestId.HasValue => [new("Đổi lịch", $"/reception/change-requests?requestId={changeRequestId.Value}")],
            _ => [new("Xem chi tiết", link)]
        };
    }

    private async Task<AiToolExecutionResult> ListReceptionSlotsAsync(HashSet<long> facilities, StaffCopilotPeriod period,
        string query, int page, CancellationToken ct)
    {
        if (_staffAvailability is null) return DataUnavailable();
        var filters = await ResolveReceptionFiltersAsync(facilities, query, ct);
        if (filters.Error is not null) return StaffTable(period, filters.Error, []);
        if (period.To.DayNumber - period.From.DayNumber > 31)
            return StaffTable(period, "Hãy chọn tối đa 32 ngày để xem giờ còn trống.", []);

        var activeDoctors = from doctor in _db.Doctors.AsNoTracking()
                            join user in _db.Users on doctor.UserId equals user.Id
                            where doctor.IsActive && user.IsActive && _db.StaffFacilityAssignments.Any(a =>
                                a.UserId == doctor.UserId && a.IsActive && a.Role == nameof(AiActorRole.Doctor) && facilities.Contains(a.FacilityId))
                            select new { doctor.Id, Name = user.FullName };
        if (filters.Doctors.Length > 0) activeDoctors = activeDoctors.Where(d => filters.Doctors.Contains(d.Id));
        if (filters.Specialties.Length > 0)
            activeDoctors = activeDoctors.Where(d => _db.DoctorSpecialties.Any(s => s.DoctorId == d.Id && filters.Specialties.Contains(s.SpecialtyId)));
        var doctors = await activeDoctors.ToDictionaryAsync(d => d.Id, d => d.Name, ct);
        var shift = StaffShift(query);
        var slots = doctors.Count == 0 ? [] : await _staffAvailability.GetAvailableSlotsAsync(new BatchSlotAvailabilityRequest
        {
            DoctorIds = doctors.Keys.ToList(), FromDate = period.From, ToDate = period.To
        }, ct);
        var available = slots.Where(s => shift switch
        {
            "sang" => s.StartTime.Hour < 12,
            "chieu" => s.StartTime.Hour is >= 12 and < 18,
            "toi" => s.StartTime.Hour >= 18,
            _ => true
        }).OrderBy(s => s.SlotDate).ThenBy(s => s.StartTime).ThenBy(s => s.DoctorId).ThenBy(s => s.SlotId).ToArray();
        var rows = available.Skip(StaffOffset(page)).Take(StaffPageSize).Select(s =>
            new StaffLookupRow([IsoDate(s.SlotDate), $"{Time(s.StartTime)}–{Time(s.EndTime)}", doctors[s.DoctorId]])).ToArray();
        return StaffTable(period, $"Còn {NumberText(available.Length)} khung giờ trống.",
            [new("Khung giờ còn trống", ["Ngày", "Giờ", "Bác sĩ"], rows)], query, NextStaffPage(page, available.Length),
            actions: [new("Mở trang tiếp nhận", "/reception")]);
    }

    private async Task<ReceptionLookupFilters> ResolveReceptionFiltersAsync(HashSet<long> facilities, string text, CancellationToken ct)
    {
        var query = StaffCopilotPeriod.WithoutDates(text);
        var specialties = await _db.Specialties.AsNoTracking().Select(s => new { s.Id, s.Name }).ToListAsync(ct);
        var departments = await _db.Departments.AsNoTracking().Where(d => d.SpecialtyId.HasValue && facilities.Contains(d.FacilityId))
            .Select(d => new { Id = d.SpecialtyId!.Value, d.Name }).ToListAsync(ct);
        var matches = specialties.Concat(departments).Select(s =>
        {
            var name = AiTextNormalizer.NormalizeForComparison(s.Name);
            var shortName = Regex.Replace(name, @"^(?:chuyen )?khoa | khoa$", "");
            return new { s.Id, MatchLength = ContainsPhrase(query, name) || ContainsPhrase(query, "khoa " + shortName) ||
                ContainsPhrase(query, shortName + " khoa") ? shortName.Length : 0 };
        }).Where(s => s.MatchLength > 0).ToList();
        var specialtyIds = matches.Where(m => m.MatchLength == matches.Max(s => s.MatchLength)).Select(s => s.Id).Distinct().ToArray();
        if (specialtyIds.Length == 0 && Regex.IsMatch(query, @"\b(?:chuyen )?khoa\s+(?!nao\b|dong\b|nhieu\b|co\b|theo\b|va\b|bac si\b)[a-z]+"))
            return new([], [], "Không tìm thấy khoa phù hợp. Bạn có thể nêu rõ tên chuyên khoa.");

        long[] doctorIds = [];
        if (Regex.IsMatch(query, @"\b(?:bac si|bs)\.?\s+(?!nao\b|co\b|va\b)[a-z]"))
        {
            var names = await (from doctor in _db.Doctors.AsNoTracking()
                               join user in _db.Users on doctor.UserId equals user.Id
                               select new { doctor.Id, Name = user.FullName }).ToListAsync(ct);
            doctorIds = names.Where(d =>
            {
                var name = AiTextNormalizer.NormalizeForComparison(d.Name);
                return ContainsPhrase(query, name) || ContainsPhrase(query, "bac si " + name.Split(' ')[^1]);
            }).Select(d => d.Id).ToArray();
            if (doctorIds.Length == 0) return new([], [], "Không tìm thấy bác sĩ phù hợp. Bạn có thể nêu rõ họ tên bác sĩ.");
            if (doctorIds.Length > 1) return new([], [], "Có nhiều bác sĩ phù hợp. Hãy nhập đầy đủ họ tên bác sĩ.");
        }
        return new(specialtyIds, doctorIds, null);
    }

    private static string StaffShift(string query)
    {
        var explicitShift = Regex.Match(query, @"\bbuoi (sang|chieu|toi)\b");
        return explicitShift.Success ? explicitShift.Groups[1].Value :
            Regex.Match(query, @"\b(sang|chieu|toi) (?:mai|nay|hom (?:nay|qua)|ngay)\b").Groups[1].Value;
    }

    private static bool ContainsPhrase(string text, string phrase) =>
        phrase.Length > 0 && Regex.IsMatch(text, $@"\b{Regex.Escape(phrase)}\b", RegexOptions.CultureInvariant);

    private sealed record ReceptionLookupFilters(long[] Specialties, long[] Doctors, string? Error);
}
