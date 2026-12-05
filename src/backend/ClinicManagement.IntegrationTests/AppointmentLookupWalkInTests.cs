using System.Net.Http.Json;
using ClinicManagement.Api.Controllers;
using ClinicManagement.Application.Appointments.DTOs;
using ClinicManagement.Application.Common.Models;
using ClinicManagement.Domain.Entities;
using ClinicManagement.Domain.Enums;
using ClinicManagement.Infrastructure.Identity;
using ClinicManagement.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace ClinicManagement.IntegrationTests;

public sealed class AppointmentLookupWalkInTests(CustomWebApplicationFactory factory) : IntegrationTestBase(factory)
{
    [Fact]
    public async Task Walk_in_patient_without_account_finds_appointment_only_with_the_record_phone()
    {
        var patient = await AddPatientAsync("Trần Văn Quầy", "0909 111 222", userId: null);
        await AddAppointmentAsync("LH7701", patient.Id, 61);
        using var client = Factory.CreateClient();

        var found = Assert.Single(await LookupAsync(client, "lh 7701", "+84909111222"));
        Assert.Equal("LH7701", found.AppointmentCode);
        Assert.Equal("Trần V*** Q***", found.MaskedPatientName);
        Assert.Equal("090****222", found.MaskedPhoneNumber);

        Assert.Empty(await LookupAsync(client, "LH7701", "0909111223"));
    }

    [Fact]
    public async Task Record_phone_wins_over_account_phone_and_account_phone_is_used_only_when_record_phone_is_blank()
    {
        var withRecordPhone = await AddPatientAsync("Lý Thị Hồ Sơ", "0911000111", await AddUserAsync("Tài khoản cũ", "0911000999"));
        var withoutRecordPhone = await AddPatientAsync("Phan Minh Khách", "", await AddUserAsync("Phan Minh Khách", "0911000222"));
        await AddAppointmentAsync("LH7702", withRecordPhone.Id, 62);
        await AddAppointmentAsync("LH7703", withoutRecordPhone.Id, 63);
        using var client = Factory.CreateClient();

        var byRecord = Assert.Single(await LookupAsync(client, "LH7702", "0911000111"));
        Assert.Equal("Lý T*** H*** S***", byRecord.MaskedPatientName);
        Assert.Empty(await LookupAsync(client, "LH7702", "0911000999"));
        Assert.Equal("LH7703", Assert.Single(await LookupAsync(client, "LH7703", "0911000222")).AppointmentCode);
    }

    private static async Task<List<AppointmentLookupDto>> LookupAsync(HttpClient client, string code, string phone)
    {
        var response = await client.GetAsync($"/api/v1/appointments/lookup?query={Uri.EscapeDataString(code)}&phone={Uri.EscapeDataString(phone)}");
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<ApiResponse<List<AppointmentLookupDto>>>())!.Data!;
    }

    private async Task<Guid> AddUserAsync(string fullName, string phone)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var id = Guid.NewGuid();
        var email = $"lookup-{id:N}@test.com";
        db.Users.Add(new ApplicationUser
        {
            Id = id, UserName = email, NormalizedUserName = email.ToUpperInvariant(), Email = email,
            NormalizedEmail = email.ToUpperInvariant(), FullName = fullName, PhoneNumber = phone, IsActive = true,
            SecurityStamp = Guid.NewGuid().ToString()
        });
        await db.SaveChangesAsync();
        return id;
    }

    private async Task<Patient> AddPatientAsync(string fullName, string phone, Guid? userId)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var patient = new Patient
        {
            UserId = userId, FullName = fullName, PhoneNumber = phone,
            MedicalRecordNumber = "BN-WALKIN-" + Guid.NewGuid().ToString("N")[..8]
        };
        db.Patients.Add(patient);
        await db.SaveChangesAsync();
        return patient;
    }

    private async Task AddAppointmentAsync(string code, long patientId, int daysAhead)
    {
        var date = GetFutureWorkingDate(daysAhead);
        var slot = await CreateAvailableSlotAsync(DoctorEntityId, date, new TimeOnly(9, 0), new TimeOnly(9, 30));
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.Appointments.Add(new Appointment
        {
            ShortCode = code, AppointmentCode = "APT-261205-" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant(),
            PatientId = patientId, DoctorId = DoctorEntityId, SpecialtyId = SpecialtyEntityId, AppointmentSlotId = slot.Id,
            AppointmentDate = date, StartTime = slot.StartTime, EndTime = slot.EndTime, Status = AppointmentStatus.Pending
        });
        await db.SaveChangesAsync();
    }
}

public sealed class AppointmentLookupLockoutTests
{
    private static Task<List<int>> Miss() => Task.FromResult(new List<int>());
    private static Task<List<int>> Hit() => Task.FromResult(new List<int> { 1 });

    [Fact]
    public async Task Five_misses_lock_only_the_same_ip_and_code_pair_not_the_owner_on_another_ip()
    {
        var clock = new Clock();
        var attempts = new AppointmentLookupAttempts(clock);
        for (var i = 0; i < 4; i++)
            Assert.Empty((await attempts.RunAsync("attacker", i % 2 == 0 ? "LH0101" : "lh 101", Miss))!);
        Assert.Empty((await attempts.RunAsync("attacker", "LH0101", Miss))!);

        Assert.Null(await attempts.RunAsync("attacker", "LH0101", Hit));
        Assert.Equal([1], await attempts.RunAsync("owner", "LH0101", Hit));

        clock.Utc = clock.Utc.AddMinutes(15);
        Assert.Equal([1], await attempts.RunAsync("attacker", "LH0101", Hit));
    }

    [Fact]
    public async Task Code_locks_for_everyone_only_after_twenty_misses_from_at_least_three_ips()
    {
        var clock = new Clock();
        var attempts = new AppointmentLookupAttempts(clock);
        for (var i = 0; i < 8; i++)
            Assert.Empty((await attempts.RunAsync($"ip-{i % 2}", "LH0202", Miss))!);
        for (var i = 0; i < 2; i++)
            Assert.Empty((await attempts.RunAsync($"pair-{i}", "LH0202", Miss))!);
        Assert.Equal([1], await attempts.RunAsync("owner", "LH0202", Hit));

        var spread = new AppointmentLookupAttempts(clock);
        for (var i = 0; i < 19; i++)
            Assert.Empty((await spread.RunAsync($"ip-{i % 5}", "LH0303", Miss))!);
        Assert.Equal([1], await spread.RunAsync("owner", "LH0303", Hit));
        Assert.Empty((await spread.RunAsync("ip-4", "LH0303", Miss))!);
        Assert.Null(await spread.RunAsync("owner-2", "LH0303", Hit));
        Assert.Equal([1], await spread.RunAsync("owner-2", "LH0404", Hit));

        clock.Utc = clock.Utc.AddMinutes(15);
        Assert.Equal([1], await spread.RunAsync("owner-2", "LH0303", Hit));
    }

    [Fact]
    public async Task Two_ips_exhausting_their_own_attempts_do_not_lock_the_code_for_the_owner()
    {
        var attempts = new AppointmentLookupAttempts(new Clock());
        foreach (var ip in new[] { "a", "b" })
        {
            for (var i = 0; i < 5; i++)
                Assert.Empty((await attempts.RunAsync(ip, "LH0505", Miss))!);
            Assert.Null(await attempts.RunAsync(ip, "LH0505", Hit));
        }
        Assert.Equal([1], await attempts.RunAsync("owner", "LH0505", Hit));
    }

    [Fact]
    public async Task Ip_lock_still_applies_across_different_codes()
    {
        var attempts = new AppointmentLookupAttempts(new Clock());
        for (var i = 0; i < 5; i++)
            Assert.Empty((await attempts.RunAsync("scanner", $"LH{i + 700}", Miss))!);
        Assert.Null(await attempts.RunAsync("scanner", "LH0999", Hit));
        Assert.Equal([1], await attempts.RunAsync("someone-else", "LH0700", Hit));
    }

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Utc { get; set; } = DateTimeOffset.UnixEpoch;
        public override DateTimeOffset GetUtcNow() => Utc;
    }
}
