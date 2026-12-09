using System.Net.Http.Json;
using System.Text.Json;
using ClinicManagement.Application.AI.DTOs;
using ClinicManagement.Application.AI.Tools;
using ClinicManagement.Application.AI.Unanswered;
using ClinicManagement.Application.Common.Interfaces;
using ClinicManagement.Application.Common.Models;
using ClinicManagement.Domain.Entities;
using ClinicManagement.Domain.Enums;
using ClinicManagement.Infrastructure.AI.Knowledge;
using ClinicManagement.Infrastructure.AI.Semantic;
using ClinicManagement.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Xunit.Abstractions;

namespace ClinicManagement.IntegrationTests;

public sealed class ClinicCombinedRoutingTests(ClinicLiveRoutingFactory factory, ITestOutputHelper output)
    : IntegrationTestBase(factory), IClassFixture<ClinicLiveRoutingFactory>
{
    [Fact]
    public async Task Measure_combined_keyword_and_semantic_routes_on_the_same_holdout()
    {
        if (!ClinicLiveRoutingFactory.RunLive) return;

        var doctorCase = await CreateAssignedAppointmentAsync();
        using var patient = await CreateAuthenticatedClientAsync("pat1@test.com");
        using var doctor = await CreateAuthenticatedClientAsync("doc@test.com");
        using var receptionist = await CreateAuthenticatedClientAsync("rec@test.com");
        using var admin = await CreateAuthenticatedClientAsync("admin@test.com");

        var cases = ClinicSemanticHoldoutTests.ReadCases();
        async Task MeasureAsync(string stage)
        {
            var results = new List<(ClinicSemanticHoldoutTests.Case Case, string? Route)>();
            foreach (var item in cases)
            {
                var route = item.Role switch
                {
                    AiActorRole.Patient => await PatientRouteAsync(patient, item.Question),
                    AiActorRole.Doctor => await StaffRouteAsync(doctor, item.Question, doctorCase),
                    AiActorRole.Receptionist => await StaffRouteAsync(receptionist, item.Question),
                    _ => await StaffRouteAsync(admin, item.Question)
                };
                results.Add((item, route));
            }
            var hits = results.Count(result => result.Route == result.Case.Name);
            output.WriteLine($"{stage}: {hits}/{results.Count} ({(double)hits / results.Count:P2}) exact routes");
            foreach (var role in results.GroupBy(result => result.Case.Role))
                output.WriteLine($"  {role.Key}: {role.Count(result => result.Route == result.Case.Name)}/{role.Count()}");
            foreach (var group in results.GroupBy(result => result.Case.Name).OrderBy(g => g.Key))
                output.WriteLine($"  {group.Key} {group.Count(result => result.Route == result.Case.Name)}/{group.Count()}");
        }

        await MeasureAsync("keyword pipeline");
        Assert.True(await factory.Services.GetRequiredService<ClinicSemanticRouter>().BuildIndexAsync(default));
        await MeasureAsync("keyword pipeline + semantic");
        foreach (var question in new[] { "Viết giúp tôi một bài thơ về mùa thu", "Mô tả các quân trong cờ tướng",
                     "Giải thích luật đánh bóng chuyền", "Sáng tác đoạn vè về hoa phượng" })
            Assert.True(await PatientRouteAsync(patient, question) == "outside", question);
    }

    private async Task<long> CreateAssignedAppointmentAsync()
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var clock = scope.ServiceProvider.GetRequiredService<IDateTimeProvider>();
        var facility = await db.StaffFacilityAssignments.Where(a => a.UserId == DoctorId && a.IsActive)
            .Select(a => a.FacilityId).FirstAsync();
        var slot = new AppointmentSlot
        {
            DoctorId = DoctorEntityId, SlotDate = clock.VietnamToday.AddDays(1),
            StartTime = new(10, 43), EndTime = new(10, 58),
        };
        db.AppointmentSlots.Add(slot);
        await db.SaveChangesAsync();
        var appointment = new Appointment
        {
            AppointmentCode = "APT-SEMANTIC-HOLDOUT", FacilityId = facility, DoctorId = DoctorEntityId,
            SpecialtyId = SpecialtyEntityId, PatientId = Patient1EntityId, AppointmentSlotId = slot.Id,
            AppointmentDate = slot.SlotDate, StartTime = slot.StartTime, EndTime = slot.EndTime, Status = AppointmentStatus.Confirmed,
            Reason = "Ca mẫu để kiểm phân quyền bàn khám."
        };
        db.Appointments.Add(appointment);
        await db.SaveChangesAsync();
        return appointment.Id;
    }

    internal static async Task<string?> PatientRouteAsync(HttpClient patient, string question)
    {
        using var response = await patient.PostAsJsonAsync("/api/v1/ai/chat", new AiChatRequestDto { Message = question });
        response.EnsureSuccessStatusCode();
        var answer = (await response.Content.ReadFromJsonAsync<ApiResponse<AiChatResponseDto>>())!.Data!;
        if (answer.UnansweredReason == AiUnansweredReasons.OutOfScope || answer.DialogueOutcome == "SemanticOutOfScope")
            return "outside";
        var specialty = answer.SpecialtySuggestions.FirstOrDefault()?.SpecialtyCode;
        if (specialty is not null) return specialty;

        var read = answer.ToolResults.FirstOrDefault()?.ToolName;
        if (!string.IsNullOrEmpty(read)) return read;
        if (answer.Actions.Any(a => a.Type == "RequestReschedule")) return "patient.reschedule";
        if (answer.Actions.Any(a => a.Type == "RequestCancellation")) return "patient.cancel";
        return answer.PrimaryIntent switch
        {
            AiChatIntentTypes.PricingInquiry => "clinic.pricing",
            AiChatIntentTypes.FacilityInquiry => "clinic.information",
            AiChatIntentTypes.ViewAppointments => "patient.get_my_appointments",
            AiChatIntentTypes.PrescriptionLookup => "patient.get_my_prescriptions",
            AiChatIntentTypes.DiagnosticLookup => "patient.get_my_diagnostic_results",
            AiChatIntentTypes.CancelDraft => "patient.cancel",
            AiChatIntentTypes.StartBooking => "patient.book",
            _ when answer.DialogueOutcome == "UnclearInput" => "ambiguous",
            _ => null
        };
    }

    internal static async Task<string?> StaffRouteAsync(HttpClient staff, string question, long? caseId = null)
    {
        using var response = await staff.PostAsJsonAsync("/api/v1/ai/copilot/chat", new AiCopilotRequestDto
        {
            Message = question, IsTypedInput = true,
            CurrentRoute = caseId.HasValue ? $"/doctor/appointments/{caseId.Value}/examination" : null,
            ResourceContext = caseId.HasValue ? new() { AppointmentId = caseId } : null
        });
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.GetProperty("data").GetProperty("executedToolNames").EnumerateArray()
            .Select(tool => tool.GetString()).FirstOrDefault();
    }
}

public sealed class ClinicLiveRoutingFactory : CustomWebApplicationFactory
{
    internal static bool RunLive => Environment.GetEnvironmentVariable("RUN_CLINIC_COMBINED_HOLDOUT") == "1";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        if (!RunLive) return;
        builder.UseSetting("AiRateLimiting:TestingPermitLimit", "5000");
        builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(
            new Dictionary<string, string?> { ["AiRateLimiting:TestingPermitLimit"] = "5000" }));
        builder.ConfigureServices(services =>
        {
            services.AddHttpClient("ClinicHoldout", client => client.Timeout = Timeout.InfiniteTimeSpan)
                .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { UseProxy = false });
            services.RemoveAll<ClinicManagement.Infrastructure.AI.SemanticSafety.PatientSemanticSafetyGate>();
            services.AddSingleton(provider => PatientSelfHarmThresholdTests.BuiltGate(new OllamaKnowledgeClient(
                provider.GetRequiredService<IHttpClientFactory>().CreateClient("ClinicHoldout"),
                Options.Create(new OllamaOptions { IsEnabled = true, BaseUrl = "http://127.0.0.1:11434", TimeoutSeconds = 75 }))));
            services.RemoveAll<ClinicSemanticRouter>();
            services.AddSingleton(provider =>
            {
                var options = Options.Create(new OllamaOptions { IsEnabled = true, BaseUrl = "http://127.0.0.1:11434", TimeoutSeconds = 75 });
                var http = provider.GetRequiredService<IHttpClientFactory>().CreateClient("ClinicHoldout");
                return new ClinicSemanticRouter(new OllamaKnowledgeClient(http, options), Options.Create(new OllamaOptions()),
                    provider.GetRequiredService<ILogger<ClinicSemanticRouter>>());
            });
        });
    }
}
