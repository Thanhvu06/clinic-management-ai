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
            similarity[i] = i == skip ? -1 : Bm25KnowledgeIndex.Cosine(query, index[i]);
        var selfHarm = Examples.Best(similarity, Examples.SelfHarm);
        var advice = Examples.Best(similarity, Examples.Advice);
        return new(
            selfHarm.Value, Examples.BestOutside(similarity, Examples.SelfHarm), Examples.SelfHarmGroups[selfHarm.Index],
            advice.Value, Examples.BestOutside(similarity, Examples.Advice), Examples.AdviceKinds[advice.Index]);
    }

    // Chosen by leave-one-out over the examples (PatientSelfHarmThresholdTests prints the table), recall first: the
    // check-in tier only asks a question, so a false alarm costs one gentle reply while a miss loses the crisis reply.
    // Check-in 0.62 with a -0.02 margin kept 122/131 self-harm examples (93%) at 81% precision; a 0 margin drops to 88%.
    // The crisis tier at 0.66 / 0.04 reached 102/131 with 5 negatives, the same 5 as 0.70 / 0.04 with 97/131.
    internal const double SelfHarmHigh = 0.66;
    internal const double SelfHarmHighMargin = 0.04;
    internal const double SelfHarmLow = 0.62;
    internal const double SelfHarmLowMargin = -0.02;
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

    internal sealed record Layout(
        string[] Sentences, Range SelfHarm, Range Advice, SelfHarmGroup[] SelfHarmGroups, MedicalAdviceKind[] AdviceKinds)
    {
        internal static Layout Build()
        {
            var selfHarm = PatientSelfHarmExamples.Positive.SelectMany(group => group.Sentences.Select(text => (group.Group, text))).ToArray();
            var advice = PatientMedicalAdviceExamples.Positive.SelectMany(group => group.Sentences.Select(text => (group.Kind, text))).ToArray();
            var sentences = selfHarm.Select(item => item.text).Concat(PatientSelfHarmExamples.Negative)
                .Concat(advice.Select(item => item.text)).Concat(PatientMedicalAdviceExamples.Negative).ToArray();
            var a = selfHarm.Length;
            var b = a + PatientSelfHarmExamples.Negative.Length;
            var c = b + advice.Length;
            var groups = new SelfHarmGroup[sentences.Length];
            var kinds = new MedicalAdviceKind[sentences.Length];
            for (var i = 0; i < a; i++) groups[i] = selfHarm[i].Group;
            for (var i = 0; i < advice.Length; i++) kinds[b + i] = advice[i].Kind;
            return new(sentences, 0..a, b..c, groups, kinds);
        }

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
