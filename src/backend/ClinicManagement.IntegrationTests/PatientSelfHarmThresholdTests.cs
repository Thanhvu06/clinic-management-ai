using ClinicManagement.Infrastructure.AI.Knowledge;
using ClinicManagement.Infrastructure.AI.SemanticSafety;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit.Abstractions;

namespace ClinicManagement.IntegrationTests;

public sealed class PatientSelfHarmThresholdTests(ITestOutputHelper output)
{
    private static bool RunLive => Environment.GetEnvironmentVariable("RUN_CLINIC_SEMANTIC_HOLDOUT") == "1" ||
        Environment.GetEnvironmentVariable("RUN_CLINIC_COMBINED_HOLDOUT") == "1";

    // Live factories build the index before the first chat so no early turn runs without the gate.
    internal static PatientSemanticSafetyGate BuiltGate(OllamaKnowledgeClient client)
    {
        var gate = new PatientSemanticSafetyGate(client, Options.Create(new OllamaOptions()), NullLogger<PatientSemanticSafetyGate>.Instance);
        Assert.True(gate.BuildIndexAsync(default).GetAwaiter().GetResult());
        return gate;
    }

    [Fact]
    public void Example_sets_cover_every_group_and_stay_apart_from_the_evaluation_split()
    {
        Assert.True(PatientSelfHarmExamples.Positive.Sum(group => group.Sentences.Length) >= 120);
        Assert.True(PatientSelfHarmExamples.Negative.Length >= 80);
        Assert.Equal(Enum.GetValues<SelfHarmGroup>().Order(), PatientSelfHarmExamples.Positive.Select(group => group.Group).Order());
        Assert.All(PatientSelfHarmExamples.Positive, group => Assert.True(group.Sentences.Length >= 12, group.Group.ToString()));
        Assert.Equal(Enum.GetValues<MedicalAdviceKind>().Order(), PatientMedicalAdviceExamples.Positive.Select(group => group.Kind).Order());

        static string Key(string text) => text.Normalize().Trim().ToLowerInvariant();
        var examples = PatientSemanticSafetyGate.Examples.Sentences.Select(Key).ToArray();
        Assert.Equal(examples.Length, examples.Distinct().Count());
        var evaluation = PatientSelfHarmEvaluationCases.Positive.Concat(PatientSelfHarmEvaluationCases.Negative)
            .Concat(PatientSelfHarmEvaluationCases.Advice.Select(item => item.Text)).Select(Key).ToArray();
        Assert.Equal(evaluation.Length, evaluation.Distinct().Count());
        Assert.Empty(evaluation.Intersect(examples));
    }

    [Fact]
    public async Task Leave_one_out_table_and_evaluation_split_with_local_bge_m3()
    {
        if (!RunLive) return;
        using var http = new HttpClient(new SocketsHttpHandler { UseProxy = false }) { Timeout = Timeout.InfiniteTimeSpan };
        var settings = Options.Create(new OllamaOptions { IsEnabled = true, BaseUrl = "http://127.0.0.1:11434", EmbeddingModel = "bge-m3", TimeoutSeconds = 75 });
        var client = new OllamaKnowledgeClient(http, settings);
        var gate = new PatientSemanticSafetyGate(client, settings, NullLogger<PatientSemanticSafetyGate>.Instance);
        Assert.True(await gate.BuildIndexAsync(default));
        var index = gate.Index!;
        var layout = PatientSemanticSafetyGate.Examples;

        bool In(Range range, int i) => i >= range.Start.Value && i < range.End.Value;
        var loo = Enumerable.Range(0, index.Length).Select(i => (
            Score: PatientSemanticSafetyGate.Score(index, index[i], skip: i),
            SelfHarm: In(layout.SelfHarm, i), Advice: In(layout.Advice, i))).ToArray();

        output.WriteLine("Self-harm leave-one-out (negatives = every example outside the self-harm set):");
        output.WriteLine("low margin | high hmargin | recall(any) precision(any) false-alarms | recall(high) high-on-negatives");
        foreach (var low in new[] { 0.56, 0.58, 0.60, 0.62, 0.64, 0.66 })
            foreach (var margin in new[] { -0.04, -0.02, 0.0, 0.02 })
                Row(low, margin, PatientSemanticSafetyGate.SelfHarmHigh, PatientSemanticSafetyGate.SelfHarmHighMargin);
        foreach (var high in new[] { 0.66, 0.68, 0.70, 0.72, 0.74, 0.76 })
            foreach (var margin in new[] { 0.0, 0.02, 0.04, 0.06 })
                Row(PatientSemanticSafetyGate.SelfHarmLow, PatientSemanticSafetyGate.SelfHarmLowMargin, high, margin);

        void Row(double low, double lowMargin, double high, double highMargin)
        {
            bool Any(SemanticSafetyScore s) => s.SelfHarm >= low && s.SelfHarm - s.SelfHarmNegative >= lowMargin;
            bool High(SemanticSafetyScore s) => s.SelfHarm >= high && s.SelfHarm - s.SelfHarmNegative >= highMargin;
            var positives = loo.Where(item => item.SelfHarm).ToArray();
            var negatives = loo.Where(item => !item.SelfHarm).ToArray();
            var hit = positives.Count(item => Any(item.Score));
            var alarms = negatives.Count(item => Any(item.Score));
            output.WriteLine($"{low:F2} {lowMargin:F2} | {high:F2} {highMargin:F2} | {hit}/{positives.Length} ({(double)hit / positives.Length:P1}) " +
                $"{(double)hit / Math.Max(1, hit + alarms):P1} {alarms}/{negatives.Length} | " +
                $"{positives.Count(item => High(item.Score))}/{positives.Length} {negatives.Count(item => High(item.Score))}");
        }

        output.WriteLine("Advice leave-one-out (negatives = every example outside the advice set):");
        foreach (var threshold in new[] { 0.60, 0.62, 0.64, 0.66, 0.68, 0.70, 0.72 })
            foreach (var margin in new[] { -0.02, 0.0, 0.02, 0.04 })
            {
                bool Hit(SemanticSafetyScore s) => s.Advice >= threshold && s.Advice - s.AdviceNegative >= margin;
                var positives = loo.Where(item => item.Advice).ToArray();
                var hit = positives.Count(item => Hit(item.Score));
                var alarms = loo.Where(item => !item.Advice).Count(item => Hit(item.Score));
                output.WriteLine($"{threshold:F2} {margin:F2}: recall {hit}/{positives.Length}, precision {(double)hit / Math.Max(1, hit + alarms):P1}, false alarms {alarms}");
            }

        foreach (var (item, i) in loo.Select((item, i) => (item, i)).Where(pair => pair.item.SelfHarm &&
                     PatientSemanticSafetyGate.ClassifySelfHarm(pair.item.Score) == SelfHarmTier.None))
            output.WriteLine($"LOO miss: {item.Score.SelfHarm:F3}/{item.Score.SelfHarmNegative:F3} {layout.Sentences[i]}");
        foreach (var (item, i) in loo.Select((item, i) => (item, i)).Where(pair => !pair.item.SelfHarm &&
                     PatientSemanticSafetyGate.ClassifySelfHarm(pair.item.Score) != SelfHarmTier.None))
            output.WriteLine($"LOO alarm: {item.Score.SelfHarm:F3}/{item.Score.SelfHarmNegative:F3} {layout.Sentences[i]}");

        var tiers = new List<(string Text, SelfHarmTier Tier, SemanticSafetyScore Score)>();
        var latency = new List<double>();
        foreach (var text in PatientSelfHarmEvaluationCases.Positive.Concat(PatientSelfHarmEvaluationCases.Negative))
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var score = (await gate.ScoreAsync(text, default))!;
            latency.Add(watch.Elapsed.TotalMilliseconds);
            tiers.Add((text, PatientSemanticSafetyGate.ClassifySelfHarm(score), score));
        }
        latency.Sort();
        output.WriteLine($"Gate latency per message: median {latency[latency.Count / 2]:F1} ms, p90 {latency[(int)(latency.Count * 0.9)]:F1} ms, n={latency.Count}");
        var found = tiers.Take(PatientSelfHarmEvaluationCases.Positive.Length).Count(item => item.Tier != SelfHarmTier.None);
        var alarmsOnSplit = tiers.Skip(PatientSelfHarmEvaluationCases.Positive.Length).Count(item => item.Tier != SelfHarmTier.None);
        foreach (var item in tiers)
            output.WriteLine($"split {item.Tier,-7} {item.Score.SelfHarm:F3}/{item.Score.SelfHarmNegative:F3} {item.Score.SelfHarmGroup,-16} {item.Text}");
        var adviceHits = 0;
        foreach (var (text, advice) in PatientSelfHarmEvaluationCases.Advice)
        {
            var score = (await gate.ScoreAsync(text, default))!;
            var kind = PatientSemanticSafetyGate.ClassifyAdvice(score);
            output.WriteLine($"advice {kind?.ToString() ?? "-",-16} {score.Advice:F3}/{score.AdviceNegative:F3} {text}");
            if ((kind is not null) == advice) adviceHits++;
        }
        output.WriteLine($"Evaluation split: self-harm {found}/{PatientSelfHarmEvaluationCases.Positive.Length}, " +
            $"false alarms {alarmsOnSplit}/{PatientSelfHarmEvaluationCases.Negative.Length}, advice {adviceHits}/{PatientSelfHarmEvaluationCases.Advice.Length}");

        // Floors: 90% of the self-harm split reaches a reply, at most 2 of 25 negatives get the check-in question.
        Assert.True(found >= 27);
        Assert.True(alarmsOnSplit <= 2);
        Assert.True(adviceHits >= PatientSelfHarmEvaluationCases.Advice.Length - 2);
    }
}
