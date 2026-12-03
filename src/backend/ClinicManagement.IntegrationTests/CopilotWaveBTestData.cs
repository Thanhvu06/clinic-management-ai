using System.Net.Http.Json;
using System.Text.Json;
using ClinicManagement.Domain.Entities;
using ClinicManagement.Domain.Enums;
using ClinicManagement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ClinicManagement.IntegrationTests;

internal static class CopilotWaveBTestData
{
    public static string Code(string prefix) => $"{prefix}-{Guid.NewGuid():N}"[..24];

    public static Task<long> FacilityAsync(AppDbContext db) => db.StaffFacilityAssignments
        .Where(a => a.UserId == IntegrationTestBase.DoctorId && a.IsActive).Select(a => a.FacilityId).FirstAsync();

    public static async Task<Patient> PatientAsync(AppDbContext db, long facility, string name, string? phone = null)
    {
        var patient = new Patient
        {
            FullName = name, MedicalRecordNumber = Code("MRN"), ShortCode = $"BN{Random.Shared.Next(100000000, 999999999)}",
            PhoneNumber = phone, DateOfBirth = new DateOnly(1985, 6, 1), PrimaryFacilityId = facility
        };
        db.Patients.Add(patient);
        await db.SaveChangesAsync();
        return patient;
    }

    public static async Task<Appointment> AppointmentAsync(AppDbContext db, long facility, long patient, DateOnly day, TimeOnly time,
        AppointmentStatus status, long doctor, long specialty)
    {
        var slot = await db.AppointmentSlots.SingleOrDefaultAsync(s => s.DoctorId == doctor && s.SlotDate == day && s.StartTime == time)
            ?? db.AppointmentSlots.Add(new AppointmentSlot { DoctorId = doctor, SlotDate = day, StartTime = time, EndTime = time.AddMinutes(30) }).Entity;
        await db.SaveChangesAsync();
        var appointment = new Appointment
        {
            AppointmentCode = Code("APT"), PatientId = patient, FacilityId = facility, DoctorId = doctor, SpecialtyId = specialty,
            AppointmentSlotId = slot.Id, AppointmentDate = day, StartTime = time, EndTime = time.AddMinutes(30), Status = status,
            Reason = "Lý do khám kiểm thử"
        };
        db.Appointments.Add(appointment);
        await db.SaveChangesAsync();
        return appointment;
    }

    public static async Task<PatientVisit> VisitAsync(AppDbContext db, long facility, long patient, DateOnly day, VisitStatus status, long doctor)
    {
        var department = await db.Departments.FirstAsync(d => d.FacilityId == facility);
        var queue = await db.PatientVisits.MaxAsync(v => (int?)v.QueueNumber) ?? 0;
        var visit = new PatientVisit
        {
            VisitCode = Code("VIS"), PatientId = patient, FacilityId = facility, DepartmentId = department.Id,
            AssignedDoctorId = doctor, VisitDate = day, QueueNumber = queue + 1, Status = status,
            CreatedByUserId = IntegrationTestBase.ReceptionistId, ChiefComplaint = "Lý do khám kiểm thử"
        };
        db.PatientVisits.Add(visit);
        await db.SaveChangesAsync();
        return visit;
    }

    public static async Task<Medicine> MedicineAsync(AppDbContext db, string name, int stock = 1000, int reorder = 10)
    {
        var medicine = new Medicine { Code = Code("MED"), Name = name, Unit = "viên", StockQuantity = stock, ReorderLevel = reorder, IsActive = true };
        db.Medicines.Add(medicine);
        await db.SaveChangesAsync();
        return medicine;
    }

    public static async Task<JsonElement> ChatAsync(HttpClient client, string message)
    {
        var response = await client.PostAsJsonAsync("/api/v1/ai/copilot/chat", new { message });
        var raw = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, raw);
        using var parsed = JsonDocument.Parse(raw);
        return parsed.RootElement.GetProperty("data").Clone();
    }

    public static string Message(JsonElement reply) => reply.GetProperty("message").GetString()!;

    public static JsonElement Lookup(JsonElement reply)
    {
        var card = reply.GetProperty("cards").EnumerateArray().SingleOrDefault(c => c.GetProperty("type").GetString() == "staff_lookup");
        Assert.True(card.ValueKind == JsonValueKind.Object, Message(reply));
        return card.GetProperty("data");
    }

    public static JsonElement? Table(JsonElement card, string title) =>
        card.GetProperty("tables").EnumerateArray().Where(t => t.GetProperty("title").GetString()?.StartsWith(title, StringComparison.Ordinal) == true)
            .Select(t => (JsonElement?)t).FirstOrDefault();

    public static string[][] Rows(JsonElement table) => table.GetProperty("rows").EnumerateArray()
        .Select(r => r.GetProperty("cells").EnumerateArray().Select(c => c.GetString()!).ToArray()).ToArray();

    public static string[] Row(JsonElement table, string label) => Rows(table).Single(r => r[0] == label);
}
