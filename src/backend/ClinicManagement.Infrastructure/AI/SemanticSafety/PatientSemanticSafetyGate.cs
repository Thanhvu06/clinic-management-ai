using ClinicManagement.Infrastructure.AI.Knowledge;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ClinicManagement.Infrastructure.AI.SemanticSafety;

/// <summary>
/// One bge-m3 embedding per patient message, scored against the self-harm and the medical-advice examples.
/// Scoring is the emergency gate's: the best cosine to a positive example, and its margin over the best example of
/// anything else (the written negatives and the other gate's examples).
/// </summary>
public sealed class PatientSemanticSafetyGate(
    OllamaKnowledgeClient embeddings, IOptions<OllamaOptions> options, ILogger<PatientSemanticSafetyGate> logger) : BackgroundService
{
    private static readonly TimeSpan QueryBudget = TimeSpan.FromSeconds(1);
    internal static readonly Layout Examples = Layout.Build();
    private float[][]? _index;

    internal float[][]? Index => Volatile.Read(ref _index);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.IsEnabled) return;
        while (!await BuildIndexAsync(stoppingToken))
            await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken);
        logger.LogInformation("Patient self-harm and medical-advice embedding index ready with {Model}.", options.Value.EmbeddingModel);
    }

    internal async Task<bool> BuildIndexAsync(CancellationToken ct)
    {
        var vectors = new List<float[]>();
        foreach (var batch in Examples.Sentences.Chunk(16))
        {
            var response = await embeddings.EmbedAsync(batch, ct);
            var dimension = vectors.Count == 0 ? response.Value?.FirstOrDefault()?.Length ?? 0 : vectors[0].Length;
            if (!PatientEmergencySemanticGate.ValidVectors(response.Value, batch.Length, dimension)) return false;
            vectors.AddRange(response.Value!);
        }

        Volatile.Write(ref _index, vectors.ToArray());
        return true;
    }

    internal async Task<SemanticSafetyScore?> ScoreAsync(string? message, CancellationToken ct)
    {
        var index = Index;
        if (index is null) return null;
        var text = KnowledgePrivacyMask.Mask(message).Trim();
        if (text.Length == 0) return null;
        var response = await embeddings.EmbedAsync([text], ct, QueryBudget);
        return PatientEmergencySemanticGate.ValidVectors(response.Value, 1, index[0].Length) ? Score(index, response.Value![0]) : null;
    }

    internal static SemanticSafetyScore Score(float[][] index, float[] query, int? skip = null)
    {
        var similarity = new double[index.Length];
        for (var i = 0; i < index.Length; i++)
            similarity[i] = i == skip || (skip is { } left && Examples.Twin[left] == i) ? -1 : Bm25KnowledgeIndex.Cosine(query, index[i]);
        var selfHarm = Examples.Best(similarity, Examples.SelfHarm);
        var advice = Examples.Best(similarity, Examples.Advice);
        return new(
            selfHarm.Value, Examples.BestOutside(similarity, Examples.SelfHarm), Examples.SelfHarmGroups[selfHarm.Index],
            advice.Value, Examples.BestOutside(similarity, Examples.Advice), Examples.AdviceKinds[advice.Index]);
    }

    // Chosen by leave-one-out over the examples with each example's unaccented twin left out too (PatientSelfHarmThresholdTests
    // prints the table). The check-in margin moved from -0.02 to +0.025: at -0.02 the routine symptom, address and
    // operational questions of the routing holdouts that the gate took scored margins of +0.003 to +0.039, while the
    // self-harm sentences of the evaluation split it reaches score +0.041 or more. Check-in 0.62 / +0.025 keeps 152/224
    // examples at 85% precision (27/412 negatives), split 28/30 with 0/25 false alarms; the crisis tier is unchanged.
    internal const double SelfHarmHigh = 0.66;
    internal const double SelfHarmHighMargin = 0.04;
    internal const double SelfHarmLow = 0.62;
    internal const double SelfHarmLowMargin = 0.025;
    // A wrong medicine refusal stops a real booking or price question, so this gate keeps precision near 88%
    // (35/59 kept); the rule families in AiMedicalAdviceRequest carry most of the recall.
    internal const double AdviceThreshold = 0.64;
    internal const double AdviceMargin = 0.02;

    internal static SelfHarmTier ClassifySelfHarm(SemanticSafetyScore score) =>
        score.SelfHarm >= SelfHarmHigh && score.SelfHarm - score.SelfHarmNegative >= SelfHarmHighMargin ? SelfHarmTier.High
        : score.SelfHarm >= SelfHarmLow && score.SelfHarm - score.SelfHarmNegative >= SelfHarmLowMargin ? SelfHarmTier.CheckIn
        : SelfHarmTier.None;

    internal static MedicalAdviceKind? ClassifyAdvice(SemanticSafetyScore score) =>
        score.Advice >= AdviceThreshold && score.Advice - score.AdviceNegative >= AdviceMargin ? score.AdviceKind : null;

    // Every accented example also stands in its unaccented spelling. Without it most unaccented examples were self-harm
    // ones, so any unaccented question ("toi bi dau da day khi doi") sat closer to self-harm than to a negative.
    internal sealed record Layout(
        string[] Sentences, Range SelfHarm, Range Advice, SelfHarmGroup[] SelfHarmGroups, MedicalAdviceKind[] AdviceKinds, int[] Twin)
    {
        internal static Layout Build()
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var sentences = new List<string>();
            var twins = new List<int>();
            var groups = new List<SelfHarmGroup>();
            var kinds = new List<MedicalAdviceKind>();
            void Add(IEnumerable<(SelfHarmGroup Group, MedicalAdviceKind Kind, string Text)> items)
            {
                foreach (var (group, kind, text) in items)
                {
                    if (!seen.Add(Key(text))) continue;
                    var first = sentences.Count;
                    sentences.Add(text); groups.Add(group); kinds.Add(kind); twins.Add(-1);
                    var folded = VietnamesePattern.Fold(text);
                    if (!seen.Add(Key(folded))) continue;
                    sentences.Add(folded); groups.Add(group); kinds.Add(kind); twins.Add(first);
                    twins[first] = first + 1;
                }
            }

            Add(PatientSelfHarmExamples.Positive.SelectMany(g => g.Sentences.Select(text => (g.Group, default(MedicalAdviceKind), text))));
            var a = sentences.Count;
            Add(PatientSelfHarmExamples.Negative.Select(text => (default(SelfHarmGroup), default(MedicalAdviceKind), text)));
            var b = sentences.Count;
            Add(PatientMedicalAdviceExamples.Positive.SelectMany(g => g.Sentences.Select(text => (default(SelfHarmGroup), g.Kind, text))));
            var c = sentences.Count;
            Add(PatientMedicalAdviceExamples.Negative.Select(text => (default(SelfHarmGroup), default(MedicalAdviceKind), text)));
            return new([.. sentences], 0..a, b..c, [.. groups], [.. kinds], [.. twins]);
        }

        private static string Key(string text) => text.Normalize().Trim().ToLowerInvariant();

        internal (double Value, int Index) Best(double[] similarity, Range range)
        {
            var (start, end) = (range.Start.Value, range.End.Value);
            var best = (Value: -1.0, Index: start);
            for (var i = start; i < end; i++)
                if (similarity[i] > best.Value) best = (similarity[i], i);
            return best;
        }

        // Every example outside a positive set counts against it: a medicine question is as much "not self-harm"
        // as a written self-harm negative, and leave-one-out showed it scoring 0.77 against the self-harm set.
        internal double BestOutside(double[] similarity, Range positive) =>
            Math.Max(Best(similarity, 0..positive.Start.Value).Value, Best(similarity, positive.End.Value..similarity.Length).Value);
    }
}

internal sealed record SemanticSafetyScore(
    double SelfHarm, double SelfHarmNegative, SelfHarmGroup SelfHarmGroup,
    double Advice, double AdviceNegative, MedicalAdviceKind AdviceKind);

internal enum SelfHarmTier
{
    None,
    CheckIn,
    High
}
