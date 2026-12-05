using ClinicManagement.Application.AI.Conversation;
using ClinicManagement.Application.AI.Tools;

namespace ClinicManagement.Infrastructure.AI.Semantic;

internal static partial class ClinicSemanticExamples
{
    private const int StaffExampleLimit = 30;

    internal static readonly IReadOnlyList<ClinicSemanticRoute> All =
        Patient().Concat(Reception()).Concat(Doctor()).Concat(Admin()).ToArray();

    private static ClinicSemanticRoute P(string name, string examples) =>
        Route(AiActorRole.Patient, name, examples) with { TrainingExtras = PatientTrainingExtras(name) };
    private static ClinicSemanticRoute R(string name, string examples) => Staff(AiActorRole.Receptionist, "reception." + name, examples);
    private static ClinicSemanticRoute D(string name, string examples) => Staff(AiActorRole.Doctor, "doctor." + name, examples);
    private static ClinicSemanticRoute A(string name, string examples) => Staff(AiActorRole.Admin, "admin." + name, examples);

    private static ClinicSemanticRoute Staff(AiActorRole role, string name, string samples)
    {
        var examples = samples.Split('|', StringSplitOptions.TrimEntries);
        var extra = Additional(name);
        var paddedCount = Math.Max(0, StaffExampleLimit - 2 * (examples.Length + extra.Length));
        return new(role, name, [.. examples, .. examples.Select(AiTextNormalizer.NormalizeForComparison),
            .. examples.Take(paddedCount).Select(example => $"{example} giúp mình với nhé"), .. extra,
            .. extra.Select(AiTextNormalizer.NormalizeForComparison)], Restricted: !name.StartsWith("clinic.", StringComparison.Ordinal));
    }

    private static ClinicSemanticRoute Route(AiActorRole role, string name, string examples) =>
        new(role, name, examples.Split('|', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries),
            role != AiActorRole.Patient);
}
