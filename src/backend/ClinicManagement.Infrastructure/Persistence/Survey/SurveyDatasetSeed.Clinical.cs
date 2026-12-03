using ClinicManagement.Domain.Entities;
using ClinicManagement.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace ClinicManagement.Infrastructure.Persistence.Survey;

public static partial class SurveyDatasetSeed
{
    private const string AppBookingNote = "Đặt lịch khám qua ứng dụng";
    private const string PhoneBookingNote = "Lễ tân đặt lịch qua điện thoại";

    // Each appointment, visit and order is saved on its own so the short display codes follow creation order.
    private static async Task WriteAppointmentsAsync(SurveyState state, CancellationToken ct)
    {
        var db = state.Db;
        foreach (var booking in state.Bookings.OrderBy(b => b.CreatedAtUtc).ThenBy(b => b.SlotStartVn))
        {
            var appointment = new Appointment
            {
                AppointmentCode = Code(state, "APT", DateOnly.FromDateTime(state.Vn(booking.CreatedAtUtc)), 8),
                PatientId = booking.Patient.Id, DoctorId = booking.Doctor.Doctor.Id, SpecialtyId = booking.Specialty.Id,
                FacilityId = state.Facility.Id, AppointmentSlotId = booking.Slot.Id, AppointmentDate = booking.Slot.SlotDate,
                StartTime = booking.Slot.StartTime, EndTime = booking.Slot.EndTime, Reason = booking.Case.Reason, Status = booking.Status
            };
            foreach (var history in Histories(state, booking)) appointment.Histories.Add(history);
            db.Appointments.Add(appointment);
            await db.SaveChangesAsync(ct);
            booking.AppointmentId = appointment.Id;
        }
        db.ChangeTracker.Clear();
        var holding = state.Bookings.Where(b => b.Status.HoldsSlot()).Select(b => b.Slot.Id).ToList();
        await db.AppointmentSlots.Where(s => holding.Contains(s.Id)).ExecuteUpdateAsync(s => s.SetProperty(x => x.IsBooked, true), ct);
        var codes = await db.Appointments.AsNoTracking().Where(a => a.ShortCode != null)
            .ToDictionaryAsync(a => a.Id, a => a.ShortCode!, ct);
        foreach (var booking in state.Bookings) booking.ShortCode = codes.GetValueOrDefault(booking.AppointmentId, string.Empty);
    }

    private static IEnumerable<AppointmentHistory> Histories(SurveyState state, SurveyBooking booking)
    {
        var bookedBy = booking.Patient.UserId ?? state.Reception;
        var receptionist = state.Receptionists[booking.Slot.Id % state.Receptionists.Length];
        yield return new AppointmentHistory
        {
            Action = AppointmentHistoryAction.Created, NewStatus = AppointmentStatus.Pending, PerformedByUserId = bookedBy,
            Note = booking.Patient.UserId != null ? AppBookingNote : PhoneBookingNote, CreatedAt = booking.CreatedAtUtc
        };
        if (booking.Status == AppointmentStatus.Pending) yield break;
        yield return new AppointmentHistory
        {
            Action = AppointmentHistoryAction.Confirmed, OldStatus = AppointmentStatus.Pending, NewStatus = AppointmentStatus.Confirmed,
            PerformedByUserId = receptionist, CreatedAt = booking.ConfirmedAtUtc!.Value
        };
        switch (booking.Status)
        {
            case AppointmentStatus.NoShow:
                yield return new AppointmentHistory
                {
                    Action = AppointmentHistoryAction.NoShow, OldStatus = AppointmentStatus.Confirmed, NewStatus = AppointmentStatus.NoShow,
                    Note = "Người bệnh không đến khám sau 30 phút kể từ giờ hẹn", CreatedAt = state.Utc(booking.SlotStartVn.AddMinutes(30))
                };
                break;
            case AppointmentStatus.Cancelled:
                yield return new AppointmentHistory
                {
                    Action = AppointmentHistoryAction.Cancelled, OldStatus = AppointmentStatus.Confirmed, NewStatus = AppointmentStatus.Cancelled,
                    PerformedByUserId = bookedBy, Note = SurveyCatalog.CancelReason((int)(booking.Slot.Id % 5)), CreatedAt = booking.CancelledAtUtc!.Value
                };
                break;
            case AppointmentStatus.CheckedIn:
            case AppointmentStatus.Completed:
                yield return new AppointmentHistory
                {
                    Action = AppointmentHistoryAction.CheckedIn, OldStatus = AppointmentStatus.Confirmed, NewStatus = AppointmentStatus.CheckedIn,
                    PerformedByUserId = receptionist, CreatedAt = booking.CheckedInAtUtc!.Value
                };
                if (booking.Status == AppointmentStatus.CheckedIn) break;
                yield return new AppointmentHistory
                {
                    Action = AppointmentHistoryAction.InConsultation, OldStatus = AppointmentStatus.CheckedIn, NewStatus = AppointmentStatus.InConsultation,
                    PerformedByUserId = booking.Doctor.UserId, CreatedAt = booking.ConsultationAtUtc!.Value
                };
                yield return new AppointmentHistory
                {
                    Action = AppointmentHistoryAction.Completed, OldStatus = AppointmentStatus.InConsultation, NewStatus = AppointmentStatus.Completed,
                    PerformedByUserId = booking.Doctor.UserId, CreatedAt = booking.CompletedAtUtc!.Value
                };
                break;
            case AppointmentStatus.PendingReschedule:
            case AppointmentStatus.PendingCancellation:
                var reschedule = booking.Status == AppointmentStatus.PendingReschedule;
                yield return new AppointmentHistory
                {
                    Action = reschedule ? AppointmentHistoryAction.RescheduleRequested : AppointmentHistoryAction.CancelRequested,
                    OldStatus = AppointmentStatus.Confirmed, NewStatus = booking.Status, PerformedByUserId = bookedBy,
                    Note = ChangeReason(booking), CreatedAt = booking.ChangeAtUtc!.Value
                };
                break;
        }
    }

    private static string ChangeReason(SurveyBooking booking) => booking.Change == Domain.Enums.AppointmentChangeRequestType.Reschedule
        ? "Xin đổi sang ngày khác vì trùng lịch làm việc"
        : "Xin hủy lịch vì có việc gia đình đột xuất";

    private static async Task WriteVisitsAsync(SurveyState state, CancellationToken ct)
    {
        var db = state.Db;
        var queues = new Dictionary<(long DepartmentId, DateOnly Date), int>();
        var visitCodes = new HashSet<string>();
        var visits = state.Bookings.Where(b => b.CheckedInAtUtc.HasValue).OrderBy(b => b.CheckedInAtUtc).ToList();
        foreach (var booking in visits)
        {
            var department = state.DepartmentOf(booking.Specialty);
            var date = booking.Slot.SlotDate;
            var queue = queues[(department.Id, date)] = queues.GetValueOrDefault((department.Id, date)) + 1;
            var baseCode = $"VIS-{date:yyyyMMdd}-{queue:D4}";
            var code = baseCode;
            while (!visitCodes.Add(code)) code = $"{baseCode}-{state.Rng.Next(100, 1000)}";
            var completed = booking.Status == AppointmentStatus.Completed;
            var visit = new PatientVisit
            {
                VisitCode = code, AppointmentId = booking.AppointmentId, PatientId = booking.Patient.Id, FacilityId = state.Facility.Id,
                DepartmentId = department.Id, AssignedDoctorId = booking.Doctor.Doctor.Id, VisitDate = date, ArrivalType = VisitArrivalType.Scheduled,
                ChiefComplaint = booking.Case.Reason, QueueNumber = queue, Status = completed ? VisitStatus.Completed : VisitStatus.WaitingForDoctor,
                CheckedInAtUtc = booking.CheckedInAtUtc!.Value, CreatedAtUtc = booking.CheckedInAtUtc.Value, CreatedByUserId = state.Reception,
                ConsultationStartedAtUtc = booking.ConsultationAtUtc, CompletedAtUtc = booking.CompletedAtUtc, UpdatedAtUtc = booking.CompletedAtUtc
            };
            if (completed)
            {
                visit.VisitSummary = new VisitSummary
                {
                    AppointmentId = booking.AppointmentId, DoctorId = booking.Doctor.Doctor.Id, ChiefComplaint = booking.Case.Reason,
                    ClinicalFindings = booking.Case.Findings, DiagnosisCode = booking.Case.Code, Diagnosis = booking.Case.Diagnosis,
                    Summary = $"Đã khám, chẩn đoán {booking.Case.Diagnosis.ToLowerInvariant()}.", TreatmentPlan = booking.Case.Plan,
                    FollowUpInstruction = "Tái khám khi triệu chứng không cải thiện hoặc nặng hơn.",
                    CreatedAtUtc = booking.ConsultationAtUtc!.Value, CompletedAtUtc = booking.CompletedAtUtc
                };
                visit.VitalSigns = Vitals(state, booking);
            }
            db.PatientVisits.Add(visit);
            await db.SaveChangesAsync(ct);
            booking.VisitId = visit.Id;
            booking.QueueNumber = queue;
            if (db.ChangeTracker.Entries().Count() > 300) db.ChangeTracker.Clear();
        }
        foreach (var ((departmentId, date), last) in queues)
            db.DailyQueueSequences.Add(new DailyQueueSequence { FacilityId = state.Facility.Id, DepartmentId = departmentId, Date = date, LastNumber = last });
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
    }

    private static AppointmentVitalSigns Vitals(SurveyState state, SurveyBooking booking)
    {
        var rng = state.Rng;
        var age = booking.Patient.DateOfBirth is { } birth ? booking.Slot.SlotDate.Year - birth.Year : 40;
        var male = booking.Patient.Gender == Gender.Male;
        decimal height = age < 16 ? 85 + age * 6 + rng.Next(-4, 5) : (male ? 164 : 154) + rng.Next(0, 12);
        decimal weight = age < 16 ? 11 + age * 2.6m + rng.Next(-2, 3) : Math.Round(height - 105 + rng.Next(-8, 12), 1);
        var systolic = age < 16 ? 100 + rng.Next(0, 12) : 112 + Math.Max(0, age - 40) / 2 + rng.Next(-6, 12);
        if (booking.Case.Code == "I10") systolic += 18;
        var fever = booking.Case.Reason.Contains("sốt", StringComparison.OrdinalIgnoreCase);
        return new AppointmentVitalSigns
        {
            AppointmentId = booking.AppointmentId,
            Temperature = fever ? 37.8m + rng.Next(0, 9) / 10m : 36.4m + rng.Next(0, 7) / 10m,
            BloodPressureSystolic = systolic, BloodPressureDiastolic = systolic - 40 + rng.Next(-4, 6),
            HeartRate = (age < 16 ? 90 : 70) + rng.Next(0, 16), RespiratoryRate = (age < 16 ? 22 : 16) + rng.Next(0, 4),
            Height = height, Weight = weight, Bmi = AppointmentVitalSigns.CalculateBmi(weight, height), SpO2 = 96 + rng.Next(0, 4),
            RecordedAtUtc = booking.CheckedInAtUtc!.Value.AddMinutes(3), RecordedByUserId = booking.Doctor.UserId
        };
    }

    private static async Task WriteDiagnosticsAsync(SurveyState state, CancellationToken ct)
    {
        var db = state.Db;
        var services = await db.DiagnosticServices.AsNoTracking().Include(s => s.Parameters).ToDictionaryAsync(s => s.Code, ct);
        foreach (var booking in state.Bookings.Where(b => b.Ordered).OrderBy(b => b.OrderedAtUtc))
        {
            var service = services[booking.Case.ServiceCode!];
            var ordered = booking.OrderedAtUtc!.Value;
            var result = booking.ResultAtUtc!.Value;
            var specimen = service.SpecimenType != null;
            var item = new DiagnosticOrderItem
            {
                DiagnosticServiceId = service.Id, Status = DiagnosticItemStatus.Completed,
                SpecimenStatus = specimen ? SpecimenStatus.Received : SpecimenStatus.NotRequired,
                CollectedAtUtc = specimen ? ordered.AddMinutes(4) : null, ReceivedAtUtc = specimen ? ordered.AddMinutes(7) : null,
                CollectedByUserId = specimen ? state.Technician : null, ReceivedByUserId = specimen ? state.Technician : null,
                Result = RealisticDevelopmentSeed.Result(service, state.Technician, result)
            };
            var order = new DiagnosticOrder
            {
                OrderCode = $"DX-{booking.Slot.SlotDate:yyyyMMdd}-{state.Rng.Next(0x100000, 0x1000000):X6}", PatientVisitId = booking.VisitId,
                PatientId = booking.Patient.Id, OrderingDoctorId = booking.Doctor.Doctor.Id, FacilityId = state.Facility.Id,
                ClinicalIndication = booking.Case.Indication, Status = DiagnosticOrderStatus.Completed, OrderedAtUtc = ordered,
                StartedAtUtc = ordered.AddMinutes(3), StartedByUserId = state.Technician, CompletedAtUtc = result, CompletedByUserId = state.Technician,
                ReviewedAtUtc = result.AddMinutes(3), ReviewedByDoctorId = booking.Doctor.Doctor.Id, Items = [item]
            };
            db.DiagnosticOrders.Add(order);
            await db.SaveChangesAsync(ct);
            if (specimen) item.SpecimenBarcode = $"SP-{booking.Slot.SlotDate:yyMMdd}-H{item.Id:D4}";
            booking.OrderItemId = item.Id;
            if (db.ChangeTracker.Entries().Count() > 300)
            {
                await db.SaveChangesAsync(ct);
                db.ChangeTracker.Clear();
            }
        }
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
    }

    private static string Code(SurveyState state, string prefix, DateOnly date, int length)
    {
        var bytes = new byte[(length + 1) / 2];
        state.Rng.NextBytes(bytes);
        return $"{prefix}-{date:yyMMdd}-{Convert.ToHexString(bytes)[..length]}";
    }
}
