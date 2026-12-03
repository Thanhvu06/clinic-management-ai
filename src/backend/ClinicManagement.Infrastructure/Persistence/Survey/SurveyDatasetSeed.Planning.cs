using ClinicManagement.Domain.Entities;
using ClinicManagement.Domain.Enums;

namespace ClinicManagement.Infrastructure.Persistence.Survey;

public static partial class SurveyDatasetSeed
{
    private const double MainDoctorHistoryLoad = 0.32;
    private const double HistoryLoad = 0.14;
    private const double UpcomingLoad = 0.5;
    private const int QueueSize = 4;
    private const int PendingCount = 5;

    private static readonly TimeSpan TodayHistoryMargin = TimeSpan.FromMinutes(90);

    private static void PlanLockedPatient(SurveyState state)
    {
        // Three no-shows inside the 90-day window lock online booking for 30 days after the third one,
        // which keeps patient.07 locked until about three weeks after the survey database is created.
        var doctor = state.Doctors.First(d => d.Primary.SpecialtyCode == "SP07");
        var third = PreviousWorkday(state.Today.AddDays(-9));
        var second = PreviousWorkday(third.AddDays(-3));
        var first = PreviousWorkday(second.AddDays(-3));
        foreach (var day in new[] { first, second, third })
        {
            var slot = FreeSlot(state, doctor, day, new TimeOnly(9, 0)) ?? throw new InvalidOperationException("Không tìm được slot cho lịch vắng mặt mẫu.");
            Book(state, doctor, doctor.Primary, slot, state.LockedPatient, history: true, special: true).Status = AppointmentStatus.NoShow;
        }
    }

    private static void PlanMainPatient(SurveyState state)
    {
        var main = state.MainDoctor;
        var digestive = state.Doctors.First(d => d.Primary.SpecialtyCode == "SP11");
        var cardiology = main.Secondary ?? main.Primary;
        (SurveyDoctor Doctor, Specialty Specialty, int Days, TimeOnly Time, AppointmentStatus Status)[] visits =
        [
            (main, main.Primary, -40, new(8, 30), AppointmentStatus.Completed),
            (digestive, digestive.Primary, -21, new(9, 30), AppointmentStatus.Completed),
            (main, cardiology, -8, new(14, 0), AppointmentStatus.Completed),
            (main, main.Primary, 2, new(9, 0), AppointmentStatus.Confirmed),
            (main, cardiology, 8, new(14, 30), AppointmentStatus.Confirmed)
        ];
        foreach (var visit in visits)
        {
            var day = visit.Days < 0 ? PreviousWorkday(state.Today.AddDays(visit.Days)) : NextWorkday(state.Today.AddDays(visit.Days));
            var slot = FreeSlot(state, visit.Doctor, day, visit.Time) ?? FreeSlot(state, visit.Doctor, day, new TimeOnly(8, 0))
                ?? throw new InvalidOperationException("Không tìm được slot cho bệnh nhân mẫu.");
            Book(state, visit.Doctor, visit.Specialty, slot, state.MainPatient, history: visit.Days < 0, special: true).Status = visit.Status;
        }
    }

    private static void PlanTodayQueue(SurveyState state)
    {
        if (!Schedules.ClinicOperatingHoursPolicy.Standard.IsOpen(state.Today) || state.NowVn.TimeOfDay < new TimeSpan(7, 30, 0)) return;
        var doctor = state.MainDoctor;
        var slots = state.Slots.Where(s => s.DoctorId == doctor.Doctor.Id && s.SlotDate == state.Today && !state.BookedSlots.Contains(s.Id))
            .OrderBy(s => s.StartTime).ToList();
        if (slots.Count < QueueSize) return;
        // The queue holds the appointments around the current time: patients who arrived for slots that started or start soon.
        var due = slots.Where(s => s.SlotDate.ToDateTime(s.StartTime) <= state.NowVn.AddMinutes(30)).ToList();
        var queue = due.Count >= QueueSize ? due.TakeLast(QueueSize).ToList() : slots.Take(QueueSize).ToList();
        for (var i = 0; i < QueueSize; i++)
        {
            var slot = queue[i];
            var patient = PickPatient(state, doctor.Primary.SpecialtyCode, state.Today);
            if (patient is null) return;
            var booking = Book(state, doctor, doctor.Primary, slot, patient, history: false, special: true);
            booking.Status = AppointmentStatus.CheckedIn;
            var arrival = Min(booking.SlotStartVn.AddMinutes(-10), state.NowVn.AddMinutes(-2 - 6 * (QueueSize - 1 - i)));
            booking.CheckedInAtUtc = state.Utc(arrival);
            booking.CreatedAtUtc = state.Utc(booking.SlotStartVn.AddHours(-state.Rng.Next(20, 200)));
            booking.ConfirmedAtUtc = booking.CreatedAtUtc.AddMinutes(state.Rng.Next(15, 180));
        }
    }

    private static void PlanHistory(SurveyState state)
    {
        var first = state.Today.AddDays(-HistoryDays);
        var lastToday = state.NowVn - TodayHistoryMargin;
        foreach (var slot in state.Slots)
        {
            if (slot.SlotDate < first || slot.SlotDate > state.Today || state.BookedSlots.Contains(slot.Id)) continue;
            if (slot.SlotDate == state.Today && slot.SlotDate.ToDateTime(slot.EndTime) > lastToday) continue;
            var doctor = state.Doctors.First(d => d.Doctor.Id == slot.DoctorId);
            if (state.Rng.NextDouble() >= (doctor.Index == 0 ? MainDoctorHistoryLoad : HistoryLoad)) continue;
            var specialty = SpecialtyFor(state, doctor);
            if (PickPatient(state, specialty.SpecialtyCode, slot.SlotDate) is { } patient)
                Book(state, doctor, specialty, slot, patient, history: true, special: false);
        }
    }

    private static void AssignHistoryOutcomes(SurveyState state)
    {
        var history = state.Bookings.Where(b => b.IsHistory).ToList();
        var random = history.Where(b => !b.IsSpecial).OrderBy(_ => state.Rng.Next()).ToList();
        var noShowTarget = (int)Math.Round(history.Count * 0.10) - history.Count(b => b.IsSpecial && b.Status == AppointmentStatus.NoShow);
        var cancelTarget = (int)Math.Round(history.Count * 0.125);
        var noShowPatients = new HashSet<long>();
        foreach (var booking in random) booking.Status = AppointmentStatus.Completed;
        bool Eligible(SurveyBooking b) => b.Status == AppointmentStatus.Completed && !noShowPatients.Contains(b.Patient.Id)
            && b.Patient.Id != state.LockedPatient.Id;
        void MarkNoShow(SurveyBooking chosen)
        {
            chosen.Status = AppointmentStatus.NoShow;
            noShowPatients.Add(chosen.Patient.Id);
            noShowTarget--;
        }
        void PickWeighted(IReadOnlyCollection<SurveyBooking> candidates)
        {
            var pick = state.Rng.Next(candidates.Sum(b => SurveyCatalog.NoShowWeight[b.Specialty.SpecialtyCode]));
            MarkNoShow(candidates.First(b => (pick -= SurveyCatalog.NoShowWeight[b.Specialty.SpecialtyCode]) < 0));
        }

        // The current month can be only a few days old, so it gets its share first with one clearly leading department.
        var monthStart = new DateOnly(state.Today.Year, state.Today.Month, 1);
        var month = random.Where(b => b.Slot.SlotDate >= monthStart).ToList();
        var monthTarget = Math.Min(noShowTarget, Math.Max(month.Count >= 15 ? 2 : 0, (int)Math.Round(month.Count * 0.11)));
        var leader = month.Where(Eligible).GroupBy(b => b.Specialty.SpecialtyCode).Where(g => g.Count() >= 2)
            .OrderByDescending(g => SurveyCatalog.NoShowWeight[g.Key]).FirstOrDefault();
        for (var marked = 0; leader != null && marked < (monthTarget > 3 ? 3 : 2) && monthTarget > 0 && leader.FirstOrDefault(Eligible) is { } next; marked++, monthTarget--)
            MarkNoShow(next);
        var monthSpecialties = new HashSet<string>(leader is null ? [] : [leader.Key]);
        while (monthTarget-- > 0 && month.Where(b => Eligible(b) && !monthSpecialties.Contains(b.Specialty.SpecialtyCode)).ToList() is { Count: > 0 } others)
        {
            PickWeighted(others);
            monthSpecialties.UnionWith(month.Where(b => b.Status == AppointmentStatus.NoShow).Select(b => b.Specialty.SpecialtyCode));
        }
        // The month already has its share; the rest of the quota goes to earlier weeks only.
        while (noShowTarget > 0 && random.Where(b => b.Slot.SlotDate < monthStart && Eligible(b)).ToList() is { Count: > 0 } candidates)
            PickWeighted(candidates);
        foreach (var booking in random.Where(b => b.Status == AppointmentStatus.Completed).Take(cancelTarget))
            booking.Status = AppointmentStatus.Cancelled;

        foreach (var booking in history)
        {
            var start = booking.SlotStartVn;
            booking.CreatedAtUtc = state.Utc(start.AddHours(-state.Rng.Next(20, 240)));
            booking.ConfirmedAtUtc = Min(booking.CreatedAtUtc.AddMinutes(state.Rng.Next(15, 180)), state.Utc(start.AddMinutes(-40)));
            if (booking.Status == AppointmentStatus.Cancelled)
                booking.CancelledAtUtc = Min(booking.ConfirmedAtUtc.Value.AddHours(state.Rng.Next(1, 48)), state.Utc(start.AddMinutes(-60)));
            if (booking.Status != AppointmentStatus.Completed) continue;
            booking.CheckedInAtUtc = state.Utc(start.AddMinutes(-state.Rng.Next(5, 20)));
            booking.ConsultationAtUtc = state.Utc(start.AddMinutes(state.Rng.Next(0, 9)));
            booking.Ordered = booking.Case.ServiceCode != null && state.Rng.NextDouble() < 0.7;
            booking.Prescribed = booking.Case.Medicines.Length > 0 && state.Rng.NextDouble() < 0.8;
            if (booking.Ordered)
            {
                booking.OrderedAtUtc = booking.ConsultationAtUtc.Value.AddMinutes(6);
                booking.ResultAtUtc = booking.OrderedAtUtc.Value.AddMinutes(state.Rng.Next(20, 41));
                booking.CompletedAtUtc = booking.ResultAtUtc.Value.AddMinutes(state.Rng.Next(5, 11));
            }
            else booking.CompletedAtUtc = booking.ConsultationAtUtc.Value.AddMinutes(state.Rng.Next(12, 23));
            booking.Dispensed = booking.Prescribed && (booking.Slot.SlotDate < state.Today.AddDays(-1) || state.Rng.NextDouble() < 0.5);
        }
    }

    private static void PlanUpcoming(SurveyState state)
    {
        var upcoming = state.Slots.Where(s => s.SlotDate.ToDateTime(s.StartTime) > state.NowVn).ToList();
        foreach (var slot in upcoming)
        {
            if (state.BookedSlots.Contains(slot.Id) || state.Rng.NextDouble() >= UpcomingLoad) continue;
            var doctor = state.Doctors.First(d => d.Doctor.Id == slot.DoctorId);
            var specialty = SpecialtyFor(state, doctor);
            if (PickPatient(state, specialty.SpecialtyCode, slot.SlotDate) is { } patient)
                Book(state, doctor, specialty, slot, patient, history: false, special: false).Status = AppointmentStatus.Confirmed;
        }

        // Pending bookings expire at their start time, so the ones for today sit at least an hour ahead.
        var free = upcoming.Where(s => !state.BookedSlots.Contains(s.Id)).ToList();
        var todayFree = free.Where(s => s.SlotDate == state.Today && s.SlotDate.ToDateTime(s.StartTime) > state.NowVn.AddHours(1)).ToList();
        var pendingSlots = todayFree.OrderBy(_ => state.Rng.Next()).Take(2)
            .Concat(free.Where(s => s.SlotDate > state.Today && s.SlotDate <= state.Today.AddDays(6)).OrderBy(_ => state.Rng.Next()))
            .Take(PendingCount).ToList();
        foreach (var slot in pendingSlots)
        {
            var doctor = state.Doctors.First(d => d.Doctor.Id == slot.DoctorId);
            var specialty = SpecialtyFor(state, doctor);
            if (PickPatient(state, specialty.SpecialtyCode, slot.SlotDate, requireAccount: true) is not { } patient) continue;
            var booking = Book(state, doctor, specialty, slot, patient, history: false, special: false);
            booking.Status = AppointmentStatus.Pending;
            booking.CreatedAtUtc = state.Utc(state.NowVn.AddMinutes(-state.Rng.Next(40, 18 * 60)));
        }

        foreach (var booking in state.Bookings.Where(b => b.Status == AppointmentStatus.Confirmed && !b.IsHistory && b.CreatedAtUtc == default))
        {
            var created = booking.SlotStartVn.AddHours(-state.Rng.Next(20, 240));
            if (created > state.NowVn.AddHours(-1)) created = state.NowVn.AddHours(-state.Rng.Next(2, 72));
            booking.CreatedAtUtc = state.Utc(created);
            booking.ConfirmedAtUtc = Min(booking.CreatedAtUtc.AddMinutes(state.Rng.Next(15, 180)), state.Utc(state.NowVn.AddMinutes(-5)));
        }

        var changeable = state.Bookings.Where(b => b.Status == AppointmentStatus.Confirmed && !b.IsSpecial && b.Patient.UserId != null
                && b.Slot.SlotDate >= state.Today.AddDays(2))
            .OrderBy(_ => state.Rng.Next()).ToList();
        AppointmentSlot? TargetFor(SurveyBooking booking) => upcoming.FirstOrDefault(s => s.DoctorId == booking.Slot.DoctorId
            && !state.BookedSlots.Contains(s.Id) && s.SlotDate != booking.Slot.SlotDate && s.SlotDate > state.Today
            && !state.PatientDays.Contains((booking.Patient.Id, s.SlotDate)));
        var reschedule = changeable.FirstOrDefault(b => TargetFor(b) != null);
        var cancellations = changeable.Where(b => b != reschedule).Take(reschedule == null ? 3 : 2).ToList();
        foreach (var booking in cancellations.Prepend(reschedule).OfType<SurveyBooking>())
        {
            booking.ChangeAtUtc = Max(booking.ConfirmedAtUtc!.Value.AddMinutes(30), state.Utc(state.NowVn.AddHours(-state.Rng.Next(2, 20))));
            if (booking == reschedule)
            {
                booking.Change = AppointmentChangeRequestType.Reschedule;
                booking.RequestedSlot = TargetFor(booking);
                booking.Status = AppointmentStatus.PendingReschedule;
            }
            else
            {
                booking.Change = AppointmentChangeRequestType.Cancellation;
                booking.Status = AppointmentStatus.PendingCancellation;
            }
        }
    }

    private static SurveyBooking Book(SurveyState state, SurveyDoctor doctor, Specialty specialty, AppointmentSlot slot, Patient patient,
        bool history, bool special)
    {
        var booking = new SurveyBooking
        {
            Doctor = doctor, Specialty = specialty, Slot = slot, Patient = patient, IsHistory = history, IsSpecial = special,
            Case = SurveyCatalog.Case(specialty.SpecialtyCode, state.Rng.Next(12))
        };
        state.Bookings.Add(booking);
        state.BookedSlots.Add(slot.Id);
        state.PatientDays.Add((patient.Id, slot.SlotDate));
        return booking;
    }

    private static Specialty SpecialtyFor(SurveyState state, SurveyDoctor doctor) =>
        doctor.Secondary != null && state.Rng.NextDouble() < 0.25 ? doctor.Secondary : doctor.Primary;

    private static Patient? PickPatient(SurveyState state, string specialtyCode, DateOnly date, bool requireAccount = false)
    {
        var candidates = state.Patients.Where(p => p.Id != state.MainPatient.Id && p.Id != state.LockedPatient.Id
            && (!requireAccount || p.UserId != null)
            && DemoPatientDevelopmentSeed.Allows(p, specialtyCode, date) && !state.PatientDays.Contains((p.Id, date))).ToList();
        if (candidates.Count == 0) return null;
        // Every fourth patient is a regular with a chronic condition and returns about three times as often.
        var total = candidates.Sum(p => p.Id % 4 == 0 ? 3 : 1);
        var pick = state.Rng.Next(total);
        return candidates.First(p => (pick -= p.Id % 4 == 0 ? 3 : 1) < 0);
    }

    private static AppointmentSlot? FreeSlot(SurveyState state, SurveyDoctor doctor, DateOnly date, TimeOnly from) =>
        state.Slots.Where(s => s.DoctorId == doctor.Doctor.Id && s.SlotDate == date && s.StartTime >= from && !state.BookedSlots.Contains(s.Id))
            .OrderBy(s => s.StartTime).FirstOrDefault();

    private static DateOnly PreviousWorkday(DateOnly date) => date.DayOfWeek == DayOfWeek.Sunday ? date.AddDays(-1) : date;

    private static DateOnly NextWorkday(DateOnly date) => date.DayOfWeek == DayOfWeek.Sunday ? date.AddDays(1) : date;

    private static DateTime Min(DateTime left, DateTime right) => left < right ? left : right;

    private static DateTime Max(DateTime left, DateTime right) => left > right ? left : right;
}
