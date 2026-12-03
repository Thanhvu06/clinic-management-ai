using ClinicManagement.Application.AI.Tools;
using ClinicManagement.Infrastructure.AI.Semantic;

namespace ClinicManagement.IntegrationTests;

public sealed class ClinicSemanticIndexTests
{
    private static readonly ClinicSemanticRoute[] Routes =
    [
        new(AiActorRole.Patient, "appointments", ["lịch khám"], false),
        new(AiActorRole.Patient, "prices", ["phí khám"], false),
        new(AiActorRole.Doctor, "records", ["bệnh án"], true)
    ];

    private static readonly SemanticIntentIndex Index = new(Routes, new Dictionary<string, float[]>
    {
        ["lịch khám"] = [1, 0, 0, 0], ["lich kham"] = [1, 0, 0, 0],
        ["phí khám"] = [0, 1, 0, 0], ["phi kham"] = [0, 1, 0, 0],
        ["bệnh án"] = [0, 0, 1, 0], ["benh an"] = [0, 0, 1, 0],
    });

    [Fact]
    public void Includes_folded_evidence_and_abstains_when_two_intents_tie()
    {
        var appointment = SemanticIntentIndex.Select(Index.Rank([[1, 0.2f, 0, 0], [1, 0, 0, 0]], AiActorRole.Patient));
        Assert.Equal("appointments", appointment.Route?.Name);
        var ambiguous = SemanticIntentIndex.Select(Index.Rank([[1, 1, 0, 0]], AiActorRole.Patient));
        Assert.Null(ambiguous.Route);
        Assert.False(ambiguous.OutsideDomain);
    }

    [Fact]
    public void Makes_no_foreign_tool_available_and_identifies_inputs_outside_the_domain()
    {
        var forbidden = SemanticIntentIndex.Select(Index.Rank([[0, 0, 1, 0]], AiActorRole.Patient));
        Assert.True(forbidden.OutsideRole);
        var outside = SemanticIntentIndex.Select(Index.Rank([[0, 0, 0, 1]], AiActorRole.Patient));
        Assert.True(outside.OutsideDomain);
        Assert.Null(outside.Route);
    }
}
