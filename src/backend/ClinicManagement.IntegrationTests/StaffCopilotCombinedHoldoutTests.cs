using System.Diagnostics;
using ClinicManagement.Application.AI.Conversation;
using ClinicManagement.Application.AI.Tools;
using ClinicManagement.Application.Common.Interfaces;
using ClinicManagement.Domain.Entities;
using ClinicManagement.Domain.Enums;
using ClinicManagement.Infrastructure.AI.Semantic;
using ClinicManagement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit.Abstractions;

namespace ClinicManagement.IntegrationTests;

public sealed class StaffCopilotCombinedHoldoutTests(ClinicLiveRoutingFactory factory, ITestOutputHelper output)
    : IntegrationTestBase(factory), IClassFixture<ClinicLiveRoutingFactory>
{
    [Fact]
    public async Task Measure_staff_routing_with_new_holdout_questions()
    {
        if (!ClinicLiveRoutingFactory.RunLive) return;

        var groups = StaffCopilotHoldoutQuestions.Intents;
        var routes = ClinicSemanticExamples.All.Where(route => route.Role != AiActorRole.Patient).ToArray();
        Assert.Equal(routes.Select(route => (route.Role, route.Name)).Order(),
            groups.Select(group => (group.Role, group.Tool)).Order());
        var cases = groups.SelectMany(group =>
        {
            var examples = routes.Single(route => route.Role == group.Role && route.Name == group.Tool).Examples
                .Select(AiTextNormalizer.NormalizeForComparison).ToHashSet(StringComparer.Ordinal);
            var questions = group.Questions.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var normalized = questions.Select(AiTextNormalizer.NormalizeForComparison).ToArray();
            Assert.True(normalized.Distinct(StringComparer.Ordinal).Count() >= 15, group.Tool);
            Assert.DoesNotContain(normalized, examples.Contains);
            return questions.Select(question => new Question(group.Role, group.Tool, question));
        }).ToArray();

        using var doctor = await CreateAuthenticatedClientAsync("doc@test.com");
        using var receptionist = await CreateAuthenticatedClientAsync("rec@test.com");
        using var admin = await CreateAuthenticatedClientAsync("admin@test.com");
        var appointmentId = await CreateDoctorAppointmentAsync();
        var router = Factory.Services.GetRequiredService<ClinicSemanticRouter>();

        Task<string?> RunCopilotAsync(Question item) => item.Role switch
        {
            AiActorRole.Doctor => ClinicCombinedRoutingTests.StaffRouteAsync(doctor, item.Text,
                item.Tool is "doctor.summarize_open_case" or "doctor.get_patient_summary" or
                    "doctor.get_diagnostic_orders" or "doctor.get_prescription_status" ? appointmentId : null),
            AiActorRole.Receptionist => ClinicCombinedRoutingTests.StaffRouteAsync(receptionist, item.Text),
            _ => ClinicCombinedRoutingTests.StaffRouteAsync(admin, item.Text),
        };

        await MeasureAsync("keyword", cases, RunCopilotAsync);
        Assert.True(await router.BuildIndexAsync(default));
        await MeasureAsync("semantic", cases, async item =>
        {
            var match = await router.MatchAsync(item.Text, item.Role, default);
            return match is { OutsideRole: false } ? match.Route?.Name : null;
        });
        await MeasureAsync("combined", cases, RunCopilotAsync);
        output.WriteLine($"staff routes={routes.Length}; examples={routes.Sum(route => route.Examples.Length)}");
    }

    private async Task MeasureAsync(string stage, Question[] cases, Func<Question, Task<string?>> findRoute)
    {
        foreach (var sample in cases.GroupBy(item => item.Role).Select(group => group.First()))
            await findRoute(sample);

        var results = new List<(Question Item, string? Route, double Ms)>(cases.Length);
        foreach (var item in cases)
        {
            var timestamp = Stopwatch.GetTimestamp();
            var route = await findRoute(item);
            results.Add((item, route, Stopwatch.GetElapsedTime(timestamp).TotalMilliseconds));
        }

        var correct = results.Count(result => result.Route == result.Item.Tool);
        var answered = results.Count(result => result.Route is not null);
        var p95 = results.Select(result => result.Ms).Order().ElementAt((int)Math.Ceiling(cases.Length * 0.95) - 1);
        output.WriteLine(FormattableString.Invariant(
            $"{stage}: {correct}/{answered} precision={correct / (double)Math.Max(answered, 1):P2}; {correct}/{cases.Length} recall={correct / (double)cases.Length:P2}; p95={p95:F2} ms"));
        foreach (var group in results.GroupBy(result => (result.Item.Role, result.Item.Tool)))
        {
            var summary = string.Join(", ", group.GroupBy(result => result.Route ?? "(empty)")
                .OrderByDescending(picks => picks.Count()).Select(picks => $"{picks.Key}={picks.Count()}"));
            output.WriteLine($"  {group.Key.Role}/{group.Key.Tool}: {summary}");
        }
    }

    private async Task<long> CreateDoctorAppointmentAsync()
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var clock = scope.ServiceProvider.GetRequiredService<IDateTimeProvider>();
        var doctor = await db.Doctors.SingleAsync(item => item.UserId == DoctorId);
        var facility = await db.StaffFacilityAssignments.Where(item => item.UserId == DoctorId && item.IsActive)
            .Select(item => item.FacilityId).FirstAsync();
        var slot = new AppointmentSlot
        {
            DoctorId = doctor.Id, SlotDate = clock.VietnamToday.AddDays(1),
            StartTime = new(10, 43), EndTime = new(10, 58)
        };
        var appointment = new Appointment
        {
            AppointmentCode = "APT-STAFF-HOLDOUT", FacilityId = facility, DoctorId = doctor.Id,
            SpecialtyId = SpecialtyEntityId, PatientId = Patient1EntityId, AppointmentSlot = slot,
            AppointmentDate = slot.SlotDate, StartTime = slot.StartTime, EndTime = slot.EndTime,
            Status = AppointmentStatus.Confirmed, Reason = "Ca kiểm thử phạm vi bàn khám."
        };
        db.Appointments.Add(appointment);
        await db.SaveChangesAsync();
        return appointment.Id;
    }

    private sealed record Question(AiActorRole Role, string Tool, string Text);
}
