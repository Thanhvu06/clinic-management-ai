using System.Diagnostics;
using ClinicManagement.Application.AI.Conversation;
using ClinicManagement.Application.AI.Tools;
using ClinicManagement.Infrastructure.AI;
using ClinicManagement.Infrastructure.AI.Knowledge;
using ClinicManagement.Infrastructure.AI.Semantic;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit.Abstractions;

namespace ClinicManagement.IntegrationTests;

public sealed class ClinicSemanticHoldoutTests(ITestOutputHelper output)
{
    [Fact]
    public async Task Holdout_is_separate_and_optionally_measures_local_bge_m3()
    {
        var cases = ReadCases();
        var definitions = ClinicSemanticExamples.All;
        foreach (var route in definitions)
        {
            Assert.InRange(route.Examples.Distinct(StringComparer.OrdinalIgnoreCase).Count(), 15, 30);
            Assert.True(cases.Count(c => c.Role == route.Role && c.Name == route.Name) >= 10, route.Name);
            Assert.Empty(cases.Where(c => c.Role == route.Role && c.Name == route.Name)
                .Select(c => c.Question).Intersect(route.Examples, StringComparer.OrdinalIgnoreCase));
        }
        if (Environment.GetEnvironmentVariable("RUN_CLINIC_SEMANTIC_HOLDOUT") != "1") return;

        var settings = Options.Create(new OllamaOptions { IsEnabled = true, BaseUrl = "http://127.0.0.1:11434", EmbeddingModel = "bge-m3", TimeoutSeconds = 75 });
        using var http = new HttpClient(new SocketsHttpHandler { UseProxy = false }) { Timeout = Timeout.InfiniteTimeSpan };
        var client = new OllamaKnowledgeClient(http, settings);
        var routes = new List<EmbeddedRoute>();
        foreach (var route in definitions)
            routes.Add(new(route, await Embed(route.Examples, client)));
        var queries = await Embed(cases.Select(c => KnowledgePrivacyMask.Mask(c.Question)).ToArray(), client);
        var scores = cases.Zip(queries, (query, vector) => (Case: query, Rank: ClinicSemanticRouter.Rank(routes, vector, query.Role))).ToArray();

        void Report(double minimum, double margin, double domain)
        {
            var results = scores.Select(s => (s.Case, Match: ClinicSemanticRouter.Select(s.Rank, minimum, margin, domain))).ToArray();
            var predicted = results.Count(r => r.Match.Route is not null && !r.Match.OutsideRole);
            var correct = results.Count(r => !r.Match.OutsideRole && r.Match.Route?.Name == r.Case.Name);
            var expected = results.Count(r => r.Case.Name is not ("outside" or "ambiguous"));
            var outside = results.Count(r => r.Case.Name == "outside" && r.Match.OutsideDomain);
            var ambiguous = results.Count(r => r.Case.Name == "ambiguous" && r.Match.Route is null && !r.Match.OutsideDomain);
            output.WriteLine($"score {minimum:F3} margin {margin:F3} domain {domain:F3}: precision {correct}/{predicted} ({(double)correct / Math.Max(1, predicted):P2}), recall {correct}/{expected} ({(double)correct / expected:P2}), outside {outside}/10, ambiguous {ambiguous}/10");
        }

        foreach (var score in new[] { 0.55, 0.585, 0.62, 0.65, 0.68 })
            foreach (var margin in new[] { 0.015, 0.035, 0.05 })
                Report(score, margin, ClinicSemanticRouter.DomainFloor);
        Report(ClinicSemanticRouter.MinimumScore, ClinicSemanticRouter.MinimumMargin, ClinicSemanticRouter.DomainFloor);

        foreach (var sample in scores.Where(s => s.Case.Name is "outside" or "ambiguous"))
            output.WriteLine($"{sample.Case.Name}: domain cosine {sample.Rank.DomainScore:F3}");

        using var emergency = new PatientEmergencySemanticGate(client, settings, NullLogger<PatientEmergencySemanticGate>.Instance);
        Assert.True(await emergency.BuildIndexAsync(default));
        foreach (var routine in new[] { "Mắt đỏ, cộm, chảy nước mắt từ sáng", "Mắt chảy nước và cộm râm ran suốt sáng",
                     "Tối qua mắt hơi đỏ, lúc chớp rát và ứa nước", "mat do, can rat va cu chay nuoc" })
            Assert.False(await emergency.IsEmergencyAsync(routine, default), routine);

        using var router = new ClinicSemanticRouter(client, settings, NullLogger<ClinicSemanticRouter>.Instance);
        Assert.True(await router.BuildIndexAsync(default));
        var probe = await router.MatchAsync("Viết giúp tôi một bài thơ về mùa thu", AiActorRole.Patient, default);
        Assert.True(probe?.OutsideDomain);
        var latencies = new List<double>();
        for (var i = 0; i < 25; i++)
        {
            var query = cases[i * (cases.Length / 25)];
            var start = Stopwatch.GetTimestamp();
            var result = await router.MatchAsync(query.Question, query.Role, default);
            latencies.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
            if (result is null) output.WriteLine("Embedding fallback used during timed query.");
        }
        latencies.Sort();
        output.WriteLine($"Latency n={latencies.Count}: p50 {latencies[12]:F0} ms, p95 {latencies[23]:F0} ms, max {latencies[^1]:F0} ms.");
    }

    private static Case[] ReadCases() =>
        File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "Fixtures", "clinic-semantic-holdout.txt"))
            .Where(line => !string.IsNullOrWhiteSpace(line)).SelectMany(line =>
            {
                var fields = line.Split('|');
                var identity = fields[0].Split('/', 2);
                var role = Enum.Parse<AiActorRole>(identity[0]);
                var questions = fields[1..];
                return questions.Concat(questions.Length < 10
                    ? questions.Select(q => "minh muon hoi " + AiTextNormalizer.NormalizeForComparison(q))
                    : []).Select(question => new Case(role, identity[1], question));
            }).ToArray();

    private static async Task<float[][]> Embed(string[] texts, OllamaKnowledgeClient client)
    {
        var vectors = new List<float[]>();
        foreach (var batch in texts.Chunk(16))
        {
            var result = await client.EmbedAsync(batch, CancellationToken.None);
            Assert.True(result.Value?.Length == batch.Length, client.LastFailureCode);
            vectors.AddRange(result.Value!);
        }
        return vectors.ToArray();
    }

    private sealed record Case(AiActorRole Role, string Name, string Question);
}
