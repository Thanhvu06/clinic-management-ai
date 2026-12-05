using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ClinicManagement.Application.Appointments.DTOs.Doctor;
using ClinicManagement.Application.Common.Interfaces;
using ClinicManagement.Application.Visits.DTOs;
using ClinicManagement.Domain.Entities;
using ClinicManagement.Domain.Enums;
using ClinicManagement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ClinicManagement.IntegrationTests;

public class WebClinicalSafetyTests(CustomWebApplicationFactory factory) : IntegrationTestBase(factory)
{
    private async Task<PatientVisit> CreateVisitAsync(AppDbContext db)
    {
        var department = await db.Departments.SingleAsync(d => d.Code == "DEP-BASE-01" && d.Facility.IsActive);
        var date = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7));
        var queueNumber = await db.PatientVisits.Where(v => v.DepartmentId == department.Id && v.VisitDate == date)
            .MaxAsync(v => (int?)v.QueueNumber) ?? 0;
        var visit = new PatientVisit
        {
            VisitCode = $"CLINICAL-{Guid.NewGuid():N}"[..20],
            FacilityId = department.FacilityId,
            DepartmentId = department.Id,
            PatientId = Patient1EntityId,
            AssignedDoctorId = DoctorEntityId,
            VisitDate = date,
            QueueNumber = queueNumber + 1,
            CheckedInAtUtc = DateTime.UtcNow,
            Status = VisitStatus.InConsultation
        };
        db.PatientVisits.Add(visit);
        await db.SaveChangesAsync();
        return visit;
    }

    [Fact]
    public async Task VitalSignsRejectImpossibleValuesAndAcceptAbnormalBoundaries()
    {
        await AuthenticateAsync("doc@test.com");
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var visit = await CreateVisitAsync(db);
        var url = $"/api/v1/doctor/visits/{visit.Id}/vitals";

        var invalid = new SaveVitalSignsRequest[]
        {
            new() { Temperature = 45 }, new() { Temperature = 29.9m },
            new() { BloodPressureSystolic = 300, BloodPressureDiastolic = 20 },
            new() { BloodPressureSystolic = 80, BloodPressureDiastolic = 90 },
            new() { BloodPressureSystolic = 120 }, new() { HeartRate = 251 },
            new() { RespiratoryRate = 3 }, new() { SpO2 = 49 }, new() { Height = 251 }, new() { Weight = 0.9m }
        };
        foreach (var request in invalid)
        {
            var response = await Client.PutAsJsonAsync(url, request);
            Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        }
        Assert.False(await db.AppointmentVitalSigns.AnyAsync(v => v.PatientVisitId == visit.Id));

        var accepted = await Client.PutAsJsonAsync(url, new SaveVitalSignsRequest
        {
            Temperature = 44.9m, BloodPressureSystolic = 260, BloodPressureDiastolic = 160,
            HeartRate = 20, RespiratoryRate = 4, SpO2 = 50, Height = 30, Weight = 1
        });
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        var vitals = await db.AppointmentVitalSigns.SingleAsync(v => v.PatientVisitId == visit.Id);
        Assert.Equal(44.9m, vitals.Temperature);
        Assert.Equal(50, vitals.SpO2);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CompletionCannotIssueMoreThanUsableStock(bool savedDraft)
    {
        await AuthenticateAsync("doc@test.com");
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var visit = await CreateVisitAsync(db);
        var today = scope.ServiceProvider.GetRequiredService<IDateTimeProvider>().VietnamToday;
        var medicine = new Medicine { Code = $"T{Guid.NewGuid():N}"[..12], Name = "Thuốc kiểm thử tồn", Unit = "viên", StockQuantity = 10, IsActive = true };
        db.Medicines.Add(medicine);
        await db.SaveChangesAsync();
        db.MedicineBatches.Add(new MedicineBatch
        {
            MedicineId = medicine.Id, BatchNumber = "EXPIRED", ExpiryDate = today.AddDays(-1),
            QuantityReceived = 5, QuantityRemaining = 5, CreatedByUserId = DoctorId
        });
        await db.SaveChangesAsync();
        var items = new List<SavePrescriptionItemRequest>
        {
            new() { MedicineId = medicine.Id, Quantity = 6, Dosage = "1 viên", Frequency = "Ngày 2 lần", DurationDays = 3 }
        };
        if (savedDraft)
        {
            var draft = await Client.PutAsJsonAsync($"/api/v1/doctor/visits/{visit.Id}/prescription-draft",
                new SavePrescriptionDraftRequest { Items = items });
            Assert.Equal(HttpStatusCode.OK, draft.StatusCode);
        }
        var response = await Client.PostAsJsonAsync($"/api/v1/doctor/visits/{visit.Id}/complete",
            new CompleteConsultationRequest
            {
                Diagnosis = "Ca kiểm thử", Summary = "Tóm tắt kiểm thử",
                IssuePrescription = !savedDraft, PrescriptionItems = savedDraft ? null : items
            });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        using var failure = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("INSUFFICIENT_MEDICINE_STOCK", failure.RootElement.GetProperty("errorCode").GetString());
        Assert.Contains("tồn khả dụng còn 5", failure.RootElement.GetProperty("message").GetString());
        Assert.Equal(VisitStatus.InConsultation, (await db.PatientVisits.AsNoTracking().SingleAsync(v => v.Id == visit.Id)).Status);
        Assert.False(await db.Prescriptions.AnyAsync(p => p.PatientVisitId == visit.Id && p.Status == PrescriptionStatus.Issued));
    }

    [Fact]
    public async Task SaturdayAfternoonIntakeRequiresNamedDoctorBeforeCreatingVisit()
    {
        using var fixedFactory = new FixedSeedWebApplicationFactory(new DateTime(2026, 12, 5, 9, 47, 0, DateTimeKind.Utc));
        var fixedTest = new WebClinicalSafetyTests(fixedFactory);
        await fixedTest.AuthenticateAsync("rec@test.com");
        using var scope = fixedFactory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var department = await db.Departments.SingleAsync(d => d.Code == "DEP-BASE-01" && d.Facility.IsActive);
        var complaint = $"Kiểm thử vãng lai {Guid.NewGuid()}";
        var request = new ReceptionIntakeRequest
        {
            IdempotencyKey = Guid.NewGuid().ToString(), FacilityId = department.FacilityId, DepartmentId = department.Id,
            ExistingPatientId = Patient1EntityId, ChiefComplaint = complaint
        };
        var denied = await fixedTest.Client.PostAsJsonAsync("/api/v1/patient-visits/intake", request);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, denied.StatusCode);
        using var failure = JsonDocument.Parse(await denied.Content.ReadAsStringAsync());
        Assert.Equal("INTAKE_DOCTOR_REQUIRED", failure.RootElement.GetProperty("errorCode").GetString());
        Assert.False(await db.PatientVisits.AnyAsync(v => v.ChiefComplaint == complaint));

        request.AssignedDoctorId = DoctorEntityId;
        var accepted = await fixedTest.Client.PostAsJsonAsync("/api/v1/patient-visits/intake", request);
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        var visit = await db.PatientVisits.SingleAsync(v => v.ChiefComplaint == complaint);
        Assert.Equal(DoctorEntityId, visit.AssignedDoctorId);
        using var ticket = JsonDocument.Parse(await accepted.Content.ReadAsStringAsync());
        Assert.False(string.IsNullOrWhiteSpace(ticket.RootElement.GetProperty("data").GetProperty("doctorName").GetString()));
    }
}
