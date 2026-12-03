using ClinicManagement.Application.Common.Interfaces;
using ClinicManagement.Domain.Entities;
using ClinicManagement.Domain.Enums;
using ClinicManagement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

internal static class SurveySeed
{
    internal static async Task PrepareAsync(IServiceProvider services)
    {
        var db = services.GetRequiredService<AppDbContext>();
        var clock = services.GetRequiredService<IDateTimeProvider>();
        var doctorUser = await db.Users.SingleAsync(x => x.Email == "doctor@cliniccare.local");
        var doctor = await db.Doctors.SingleAsync(x => x.UserId == doctorUser.Id);
        var patient = await db.Patients.SingleAsync(x => x.Email == "patient@cliniccare.local");
        var facility = await db.Facilities.SingleAsync(x => x.Code == "CS01");
        var specialty = await db.Specialties.SingleAsync(x => x.SpecialtyCode == "SP01");
        var date = clock.VietnamToday.AddDays(1);
        var slot = await db.AppointmentSlots.SingleAsync(x =>
            x.DoctorId == doctor.Id && x.SlotDate == date && x.StartTime == new TimeOnly(9, 0));
        slot.IsBooked = true;
        db.Appointments.Add(new Appointment
        {
            AppointmentCode = "SURVEY-CONFIRMED",
            ShortCode = "LH0040",
            DoctorId = doctor.Id,
            PatientId = patient.Id,
            SpecialtyId = specialty.Id,
            FacilityId = facility.Id,
            AppointmentSlotId = slot.Id,
            AppointmentDate = date,
            StartTime = slot.StartTime,
            EndTime = slot.EndTime,
            Reason = "Lịch khảo sát đã xác nhận",
            Status = AppointmentStatus.Confirmed
        });
        await db.SaveChangesAsync();
        await db.Database.ExecuteSqlRawAsync("ALTER SEQUENCE dbo.LHDisplayCodeSequence RESTART WITH 56");

        // A stale slot makes the shift assertion exercise backend filtering as well as the UI.
        db.AppointmentSlots.Add(new AppointmentSlot
        {
            DoctorId = doctor.Id,
            SlotDate = date,
            StartTime = new TimeOnly(12, 0),
            EndTime = new TimeOnly(12, 30)
        });
        await db.SaveChangesAsync();
    }
}
